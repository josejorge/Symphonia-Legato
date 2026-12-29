// File: ScoreEditorViewModel.Selection.cs
// Description: The part of the score editor that selects several notes, cuts, copies and pastes them, and changes note lengths.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.3.0

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.NotationEngine;

namespace SymphoniaLegato.Desktop.ViewModels;

public sealed partial class ScoreEditorViewModel
{
    private static readonly IReadOnlySet<Guid> NoNotes = new HashSet<Guid>();

    /// <summary>All selected notes and rests: always an unbroken run on one staff, from
    /// <see cref="_anchor"/> to <see cref="SelectedNoteId"/>.</summary>
    [ObservableProperty] private IReadOnlySet<Guid> _selectedNoteIds = NoNotes;
    private Guid? _anchor;

    /// <summary>Copied music. Kept when another score is opened, so it can be pasted there.</summary>
    private Passage? _clipboard;

    /// <summary>The notes last copied or pasted. Pasting while exactly these are selected goes
    /// after them; replacing them with themselves would look as if nothing happened.</summary>
    private IReadOnlySet<Guid> _clipboardNotes = NoNotes;

    /// <summary>True while the palette is only showing the selected note's length.</summary>
    private bool _showingLength;

    // ── Selecting ─────────────────────────────────────────────────────

    /// <summary>Back to at most one selected note.</summary>
    private void CollapseSelection()
    {
        _anchor = SelectedNoteId;
        SelectedNoteIds = SelectedNoteId is { } id ? new HashSet<Guid> { id } : NoNotes;
        ShowSelectedLength();
    }

    // Covers code that sets SelectedNoteId directly.
    partial void OnSelectedNoteIdChanged(Guid? value) => CollapseSelection();

    partial void OnInputModeChanging(bool value)
    {
        if (!value) ShowLengthOf(FindSelected()?.Note); // entering selection mode
    }

    /// <summary>After an undo or redo, drops selected notes that no longer exist.</summary>
    private void ForgetMissingSelection()
    {
        if (CurrentStaff is not { } staff || SelectedNoteIds.Count == 0) return;
        var left = InOrder(staff).Select(n => n.Note.Id).Where(SelectedNoteIds.Contains).ToHashSet();
        if (left.Count < SelectedNoteIds.Count) SelectedNoteIds = left;
        if (_anchor is { } anchor && !left.Contains(anchor)) _anchor = SelectedNoteId;
        ShowSelectedLength();
    }

    /// <summary>Shift+arrow: moves the free end of the selection by one note.</summary>
    public void ExtendSelection(int direction)
    {
        if (CurrentStaff is not { } staff) return;
        if (SelectedNoteId is null) { MoveSelection(direction); return; }
        var notes = InOrder(staff);
        int target = notes.FindIndex(n => n.Note.Id == SelectedNoteId) + direction;
        if (target >= 0 && target < notes.Count) ExtendTo(staff, notes, target);
    }

    /// <summary>Shift+click on a note, or on the staff near one: selects everything from the
    /// first selected note to that one.</summary>
    /// <param name="noteId">The note, or null to use the one before <paramref name="insertIndex"/>.</param>
    public void ExtendSelectionTo(Guid staffId, int measureNumber, Guid? noteId, int insertIndex = int.MaxValue)
    {
        if (Staves.FirstOrDefault(s => s.Id == staffId) is not { } staff
            || staff.GetMeasure(measureNumber) is not { } measure) return;
        var line = measure.In(ActiveVoice);
        if (noteId is null && line.Count == 0) return;
        var id = noteId ?? line[Math.Clamp(insertIndex - 1, 0, line.Count - 1)].Id;

        if (SelectedNoteId is null || SelectedStaffId != staffId || !line.Exists(n => n.Id == id))
        {
            if (SelectedNoteId is not null) Report("A selection stays in one voice of one staff — started again here");
            SelectNote(staffId, measureNumber, id);
            return;
        }
        var notes = InOrder(staff);
        ExtendTo(staff, notes, notes.FindIndex(n => n.Note.Id == id));
    }

    private void ExtendTo(Staff staff, List<(Measure Measure, Note Note)> notes, int target)
    {
        var anchor = _anchor ?? SelectedNoteId;
        int from = notes.FindIndex(n => n.Note.Id == anchor);
        if (from < 0) from = target;
        SelectRun(staff, notes, from, target);
        Report($"{SelectedNoteIds.Count} selected — Ctrl+C copies, Ctrl+X cuts, Delete removes");
    }

    /// <summary>Selects from one position to another; the second is the end that moves.</summary>
    private void SelectRun(Staff staff, List<(Measure Measure, Note Note)> notes, int from, int to)
    {
        SetSelection(staff.Id, notes[to].Measure.Number, notes[to].Note.Id);
        _anchor = notes[from].Note.Id;
        var (first, last) = (Math.Min(from, to), Math.Max(from, to));
        SelectedNoteIds = notes.GetRange(first, last - first + 1).Select(n => n.Note.Id).ToHashSet();
    }

    [RelayCommand]
    private void SelectAll()
    {
        if (CurrentStaff is not { } staff || InOrder(staff) is not { Count: > 0 } notes) return;
        SelectRun(staff, notes, 0, notes.Count - 1);
        Report($"{notes.Count} selected on this staff"
            + (staff.Measures.Any(m => m.HasTwoVoices) ? $", in voice {ActiveVoice}" : ""));
    }

    /// <summary>The measures that several selected notes cover, or null.</summary>
    public LoopRange? SelectedMeasures
    {
        get
        {
            if (SelectedNoteIds.Count < 2 || CurrentStaff is not { } staff) return null;
            var numbers = InOrder(staff).Where(n => SelectedNoteIds.Contains(n.Note.Id)).Select(n => n.Measure.Number).ToList();
            return numbers.Count == 0 ? null : new LoopRange(numbers.Min(), numbers.Max());
        }
    }

    // ── Clipboard ─────────────────────────────────────────────────────

    [RelayCommand]
    private void Copy()
    {
        if (CopySelection()) Report($"Copied {_clipboard!.NoteCount} note(s) — select where they go and press Ctrl+V");
    }

    [RelayCommand]
    private void Cut()
    {
        if (!CopySelection()) return;
        DeleteSelectedNote();
        Report($"Cut {_clipboard!.NoteCount} note(s)");
    }

    private bool CopySelection()
    {
        if (CurrentStaff is not { } staff || Passage.Copy(staff, SelectedNoteIds) is not { } passage)
        {
            Report("Select a note first; Shift+click another to select everything between them");
            return false;
        }
        _clipboard = passage;
        _clipboardNotes = SelectedNoteIds;
        return true;
    }

    /// <summary>Writes the copied music from the first selected note on (or in the highlighted
    /// measure), over whatever is there.</summary>
    [RelayCommand]
    private void Paste()
    {
        if (Editor is null || CurrentStaff is not { } staff) return;
        if (_clipboard is not { } passage) { Report("Nothing to paste yet — select notes and press Ctrl+C"); return; }
        if (PastePoint(staff) is not var (measure, tick)) return;

        var (pasted, replaced) = Editor.Paste(staff.Id, measure, tick, passage, ActiveVoice);
        if (pasted.Count == 0)
        {
            Report("Cannot paste here: it would cut a triplet or other tuplet in two");
            return;
        }
        var notes = InOrder(staff);
        SelectRun(staff, notes, notes.FindIndex(n => n.Note.Id == pasted[0]), notes.FindIndex(n => n.Note.Id == pasted[^1]));
        _clipboardNotes = SelectedNoteIds;
        DisarmPlayback();
        Report($"Pasted {passage.NoteCount} note(s) in measure {measure}" + ReplacedText(replaced));
    }

    private static string ReplacedText(int replaced) =>
        replaced == 0 ? "" : $", replacing {replaced} — Ctrl+Z brings them back";

    private (int Measure, int Tick)? PastePoint(Staff staff)
    {
        var selected = InOrder(staff).Where(n => SelectedNoteIds.Contains(n.Note.Id)).ToList();
        if (selected.Count > 0 && !SelectedNoteIds.SetEquals(_clipboardNotes))
            return (selected[0].Measure.Number, selected[0].Note.TickOffset);
        if (selected.Count > 0)
        {
            var (last, note) = selected[^1];
            int end = last.EndOf(note);
            return end < last.TimeSignature.TicksPerMeasure ? (last.Number, end) : (last.Number + 1, 0);
        }
        if (staff.GetMeasure(SelectedMeasure) is not { } measure) return null;
        // No note selected: after what the measure holds, or from its start if it is full.
        bool atStart = _caretIndex == 0 || measure.RemainingIn(ActiveVoice) <= 0;
        return (measure.Number, atStart ? 0 : measure.UsedIn(ActiveVoice));
    }

    // ── Changing several notes ────────────────────────────────────────

    private void DeleteAllSelected()
    {
        if (Editor is null || CurrentStaff is not { } staff) return;
        var notes = InOrder(staff);
        int first = notes.FindIndex(n => SelectedNoteIds.Contains(n.Note.Id));
        if (first < 0) return;
        var (measure, note) = notes[first];
        var line = measure.In(note.Voice);
        int index = line.IndexOf(note), count = SelectedNoteIds.Count;
        Guid? previous = index > 0 ? line[index - 1].Id : null;
        Editor.DeleteNotes(staff.Id, SelectedNoteIds);
        SetSelection(staff.Id, measure.Number, previous, caretIndex: 0);
        DisarmPlayback();
        Report($"Deleted {count}");
    }

    private void ChangePitchOfAll(Func<Pitch, Pitch> change)
    {
        var chosen = InOrder(CurrentStaff!).Where(n => SelectedNoteIds.Contains(n.Note.Id)).Select(n => n.Note);
        if (chosen.SelectMany(n => n.Pitch is { } p ? n.ChordNotes.Prepend(p) : [])
            .Any(p => change(p).MidiNumber is < 0 or > MaxMidi))
        {
            Report("Some notes would leave the playable range — nothing was changed");
            return;
        }
        Editor!.ChangeNotes(SelectedStaffId, SelectedNoteIds, $"Move {SelectedNoteIds.Count} notes", (_, note) =>
        {
            if (note.Pitch is not { } pitch) return note; // a rest
            note.Pitch = change(pitch);
            for (int i = 0; i < note.ChordNotes.Count; i++) note.ChordNotes[i] = change(note.ChordNotes[i]);
            return note;
        });
    }

    // ── Note length ───────────────────────────────────────────────────

    [RelayCommand]
    private void ShortenNote() => StepLength(longer: false);

    [RelayCommand]
    private void LengthenNote() => StepLength(longer: true);

    /// <summary>Halves or doubles the selected note, dots included, within the palette's range.</summary>
    private void StepLength(bool longer)
    {
        if (FindSelected() is not { } sel) { Report("Select a note first"); return; }
        int value = (int)sel.Note.Duration.Value;
        value = longer ? value * 2 : value / 2;
        if (value is < (int)NoteValue.ThirtySecond or > (int)NoteValue.Whole)
        {
            Report(longer ? "A whole note is the longest" : "A 32nd note is the shortest");
            return;
        }
        SetLength(new Duration((NoteValue)value, sel.Note.Duration.Dots));
    }

    /// <summary>In selection mode, choosing a length or the dot changes the selected note.
    /// While entering notes it only sets the length of the next one.</summary>
    private void ApplyPaletteLength()
    {
        if (!InputMode && !_showingLength && SelectedNoteId is not null) SetLength(SelectedDuration);
    }

    private void SetLength(Duration duration)
    {
        if (Editor is null || FindSelected() is not { } sel) return;
        if (SelectedNoteIds.Count > 1) Report("Select a single note to change its length");
        else if (duration != sel.Note.Duration.Plain())
        {
            int? replaced = Editor.ChangeDuration(SelectedStaffId, sel.Measure.Number, sel.Note.Id, duration);
            if (replaced is null)
                Report(sel.Note.TupletGroup is null ? $"Too long: it would cross the end of measure {sel.Measure.Number}"
                    : $"Too long for this {TupletName(sel.Note.Duration.Tuplet.Actual)}");
            else Report("Length changed" + ReplacedText(replaced.Value));
            DisarmPlayback();
        }
        ShowSelectedLength(); // puts the palette back if the change was refused
    }

    private void ShowSelectedLength()
    {
        if (!InputMode) ShowLengthOf(FindSelected()?.Note);
    }

    private void ShowLengthOf(Note? note)
    {
        ActiveTuplet = note?.Duration.Tuplet.Actual ?? 0;
        if (note is null) return;
        _showingLength = true;
        Dotted = note.Duration.Dots > 0;
        SelectedDuration = note.Duration.Plain();
        _showingLength = false;
    }
}
