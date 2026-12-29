// File: ScoreEditorViewModel.cs
// Description: View model driving note entry and editing on the score canvas — duration/accidental/articulation state, target-measure resolution, and playback-cursor arming.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 4.1.0

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.NotationEngine;

namespace SymphoniaLegato.Desktop.ViewModels;

/// <summary>
/// Drives note entry, selection and navigation on the score.
/// <para>The insertion point ("caret") is always right after the selected note. With no
/// note selected it is <see cref="_caretIndex"/> in the selected measure, or the end of
/// that measure when that is null.</para>
/// </summary>
public sealed partial class ScoreEditorViewModel : ViewModelBase
{
    // Selecting several notes, the clipboard and note lengths: ScoreEditorViewModel.Selection.cs

    private const double MinZoom = 0.25, MaxZoom = 8.0, ZoomStep = 1.25;
    private const int MaxMidi = 127;

    private readonly ILayoutEngine _layout;
    private readonly IPlaybackEngine _playback;

    [ObservableProperty] private ScoreEditor? _editor;
    [ObservableProperty] private LayoutResult? _layoutResult;
    [ObservableProperty] private double _zoom = 1.0;

    /// <summary>Absolute domain tick of the playback cursor; &lt; 0 = hidden.</summary>
    [ObservableProperty] private double _playbackTick = -1.0;

    /// <summary>Measures shaded because they are being looped.</summary>
    [ObservableProperty] private LoopRange? _loop;

    // Input state. The toolbar toggles bind to these directly; they must not also carry
    // a toggle command, or one click flips the value twice and nothing happens.
    [ObservableProperty] private Duration _selectedDuration = Duration.Quarter;
    [ObservableProperty] private bool _inputRest;
    [ObservableProperty] private bool _dotted;
    [ObservableProperty] private bool _inputMode = true;   // true = note entry, false = selection
    [ObservableProperty] private bool _showHandColoring;
    [ObservableProperty] private int _selectedHandIndex;   // 0=Both,1=Right,2=Left

    // Accidental override (applied to the next entered note, then cleared)
    [ObservableProperty] private Accidental? _accidentalOverride;

    /// <summary>True while the user is choosing where a slur ends.</summary>
    [ObservableProperty] private bool _enteringSlur;
    private Guid? _slurStart;

    // Selection
    [ObservableProperty] private Guid? _selectedNoteId;
    [ObservableProperty] private int _selectedMeasure = 1;
    [ObservableProperty] private Guid _selectedStaffId;

    /// <summary>Insertion index when nothing is selected, e.g. after deleting a measure's
    /// first note. Null = end of the measure.</summary>
    private int? _caretIndex;

    public Hand SelectedHand => SelectedHandIndex switch
    {
        1 => Hand.Right,
        2 => Hand.Left,
        _ => Hand.Unassigned
    };

    /// <summary>Raised when a note is selected, carrying its absolute tick so playback can start there.</summary>
    public event EventHandler<double>? PlaybackStartTickChanged;

    /// <summary>A short message for the status bar, e.g. why an edit was refused.</summary>
    public event EventHandler<string>? StatusReported;

    public ScoreEditorViewModel(ILayoutEngine layout, IPlaybackEngine playback)
    {
        _layout = layout;
        _playback = playback;
    }

    private void Report(string message) => StatusReported?.Invoke(this, message);

    // ── Loading ───────────────────────────────────────────────────────

    /// <summary>Shows a score and resets everything that referred to the previous one.</summary>
    public void Initialize(ScoreEditor editor)
    {
        if (Editor is not null) Editor.ScoreChanged -= OnScoreChanged;
        Editor = editor;
        Editor.ScoreChanged += OnScoreChanged;

        _slurStart         = null;
        EnteringSlur       = false;
        AccidentalOverride = null;
        _caretIndex        = null;
        SelectedNoteId     = null;
        SelectedMeasure    = 1;
        ActiveVoice        = 1;
        SelectedStaffId    = editor.Score.Parts.SelectMany(p => p.Staves).FirstOrDefault()?.Id ?? Guid.Empty;
        DisarmPlayback();
        RefreshLayout();
    }

    private void OnScoreChanged(object? sender, EventArgs e)
    {
        // Undo, redo or deleting a measure can remove what was selected.
        if (SelectedNoteId is not null && FindSelected() is null)
        {
            SelectedNoteId = null;
            _caretIndex = null;
        }
        ForgetMissingSelection();
        if (Editor is { } editor)
            SelectedMeasure = Math.Clamp(SelectedMeasure, 1, Math.Max(1, editor.Score.TotalMeasures));
        RefreshLayout();
    }

    private void RefreshLayout()
    {
        if (Editor is null) return;
        LayoutResult = _layout.ComputeLayout(Editor.Score, new LayoutOptions { Zoom = Zoom });
    }

    // ── Lookups ───────────────────────────────────────────────────────

    private List<Staff> Staves => Editor?.Score.Parts.SelectMany(p => p.Staves).ToList() ?? [];

    private Staff? CurrentStaff => Staves.FirstOrDefault(s => s.Id == SelectedStaffId) ?? Staves.FirstOrDefault();

    /// <summary>Every note and rest of the active voice on a staff, in playing order.</summary>
    private List<(Measure Measure, Note Note)> InOrder(Staff staff) =>
        staff.Measures.OrderBy(m => m.Number).SelectMany(m => m.In(ActiveVoice).Select(n => (m, n))).ToList();

    private (Measure Measure, Note Note)? FindSelected()
    {
        if (SelectedNoteId is not { } id || CurrentStaff is not { } staff) return null;
        foreach (var measure in staff.Measures)
            if (measure.Notes.Find(n => n.Id == id) is { } note) return (measure, note);
        return null;
    }

    // ── Selection ─────────────────────────────────────────────────────

    /// <summary>
    /// Selects a note and arms "play from here": shows the cursor at the note and
    /// reports its absolute tick so playback starts from that point.
    /// </summary>
    public void SelectNote(Guid staffId, int measureNumber, Guid noteId)
    {
        SetSelection(staffId, measureNumber, noteId);

        double tick = AbsoluteTickOf(staffId, measureNumber, noteId);
        if (tick < 0) return;
        if (_playback.State != PlaybackState.Playing) PlaybackTick = tick; // stationary cursor
        PlaybackStartTickChanged?.Invoke(this, tick);                      // arm play-from-here
    }

    /// <summary>A mouse click on a note: selects it, and finishes a slur in progress.</summary>
    public void ClickNote(Guid staffId, int measureNumber, Guid noteId)
    {
        SelectNote(staffId, measureNumber, noteId);
        if (!EnteringSlur) return;
        if (_slurStart is null)
        {
            _slurStart = noteId;
            Report("Slur: now click the note where it ends");
        }
        else if (_slurStart != noteId) EnteringSlur = false; // completes it, see below
    }

    private void SetSelection(Guid staffId, int measureNumber, Guid? noteId, int? caretIndex = null)
    {
        SelectedStaffId = staffId;
        SelectedMeasure = measureNumber;
        _caretIndex     = caretIndex;
        // Selecting a note also moves to its voice.
        if (CurrentStaff?.GetMeasure(measureNumber)?.Notes.Find(n => n.Id == noteId) is { } note) ActiveVoice = note.Voice;
        SelectedNoteId  = noteId;
        CollapseSelection(); // even when the same note was already the selected one
    }

    /// <summary>After an edit, Space plays from the top again instead of from a note
    /// that was clicked some time ago.</summary>
    private void DisarmPlayback()
    {
        if (_playback.State != PlaybackState.Playing) PlaybackTick = -1;
        PlaybackStartTickChanged?.Invoke(this, 0);
    }

    private double AbsoluteTickOf(Guid staffId, int measureNumber, Guid noteId)
    {
        var staff = Staves.FirstOrDefault(s => s.Id == staffId);
        if (staff is null) return -1;
        double acc = 0;
        foreach (var m in staff.Measures.OrderBy(m => m.Number))
        {
            if (m.Number == measureNumber)
                return acc + (m.Notes.FirstOrDefault(n => n.Id == noteId)?.TickOffset ?? 0);
            acc += m.TimeSignature.TicksPerMeasure;
        }
        return -1;
    }

    // ── Keyboard navigation ───────────────────────────────────────────

    /// <summary>Selects the previous (-1) or next (+1) note or rest, across bar lines.</summary>
    public void MoveSelection(int direction)
    {
        if (CurrentStaff is not { } staff) return;
        var notes = InOrder(staff);
        if (notes.Count == 0) return;

        int index = notes.FindIndex(n => n.Note.Id == SelectedNoteId);
        int target = index >= 0 ? index + direction
            // Nothing selected: start from the measure the caret is in.
            : direction > 0 ? notes.FindIndex(n => n.Measure.Number >= SelectedMeasure)
            : notes.FindLastIndex(n => n.Measure.Number <= SelectedMeasure);
        if (target < 0 || target >= notes.Count) return;
        SelectNote(staff.Id, notes[target].Measure.Number, notes[target].Note.Id);
    }

    /// <summary>Jumps to the first or last note of the staff.</summary>
    public void SelectEdge(bool last)
    {
        if (CurrentStaff is not { } staff || InOrder(staff) is not { Count: > 0 } notes) return;
        var (measure, note) = last ? notes[^1] : notes[0];
        SelectNote(staff.Id, measure.Number, note.Id);
    }

    /// <summary>Moves to the start of the previous or next measure, even an empty one.</summary>
    public void MoveMeasure(int direction)
    {
        if (CurrentStaff is { } staff && staff.GetMeasure(SelectedMeasure + direction) is { } measure)
            GoTo(staff, measure, tick: 0);
    }

    /// <summary>Moves to the staff above (-1) or below (+1), at the same beat.</summary>
    public void MoveStaff(int direction)
    {
        if (CurrentStaff is not { } current) return;
        int index = Staves.IndexOf(current) + direction;
        if (index < 0 || index >= Staves.Count || Staves[index].GetMeasure(SelectedMeasure) is not { } measure) return;
        GoTo(Staves[index], measure, FindSelected()?.Note.TickOffset ?? 0);
    }

    private void GoTo(Staff staff, Measure measure, int tick)
    {
        // While entering notes, an empty place in this voice is where the next one can go.
        var candidates = measure.In(ActiveVoice);
        if (candidates.Count == 0 && !InputMode) candidates = measure.Notes;
        var note = candidates.OrderBy(n => Math.Abs(n.TickOffset - tick)).FirstOrDefault();
        if (note is not null) SelectNote(staff.Id, measure.Number, note.Id);
        else SetSelection(staff.Id, measure.Number, null);
    }

    // ── Pitch changes ─────────────────────────────────────────────────

    /// <summary>Moves the selected note, with its chord, by staff steps (following the key).</summary>
    public void StepSelectedPitch(int steps)
    {
        if (Editor is null || CurrentStaff is not { } staff || FindSelected() is not { } sel) return;
        var clef = ScorePostProcessor.ClefAt(staff, sel.Measure.Number);
        var key  = ScorePostProcessor.KeyAt(Editor.Score, staff, sel.Measure.Number);
        ChangeSelectedPitch(p => StaffPositionCalculator.FromStaffPosition(
            StaffPositionCalculator.Calculate(p, clef) + steps, clef, key));
    }

    /// <summary>Moves the selected note, with its chord, by whole octaves.</summary>
    public void ShiftSelectedOctave(int octaves) =>
        ChangeSelectedPitch(p => new Pitch(p.Name, p.Accidental, p.Octave + octaves));

    private void ChangeSelectedPitch(Func<Pitch, Pitch> change)
    {
        if (Editor is null) return;
        if (SelectedNoteIds.Count > 1) { ChangePitchOfAll(change); return; }
        if (FindSelected() is not { } sel || sel.Note.Pitch is not { } pitch) return;
        var root  = change(pitch);
        var chord = sel.Note.ChordNotes.Select(change).ToList();
        if (chord.Append(root).Any(p => p.MidiNumber is < 0 or > MaxMidi))
        {
            Report("That is outside the playable range");
            return;
        }
        Editor.SetPitches(SelectedStaffId, sel.Measure.Number, sel.Note.Id, root, chord);
        _ = _playback.PreviewNoteAsync(root);
    }

    // ── Input state ───────────────────────────────────────────────────

    [RelayCommand]
    private void ToggleInputMode() => InputMode = !InputMode;

    [RelayCommand]
    private void SelectDuration(NoteValue value)
    {
        SelectedDuration = new Duration(value, Dotted ? 1 : 0);
        ApplyPaletteLength();
    }

    [RelayCommand]
    private void ToggleDot() => Dotted = !Dotted;

    partial void OnDottedChanged(bool value)
    {
        SelectedDuration = new Duration(SelectedDuration.Value, value ? 1 : 0);
        ApplyPaletteLength();
    }

    [RelayCommand]
    private void ToggleRest() => InputRest = !InputRest;

    partial void OnInputModeChanged(bool value)
    {
        if (value) ActiveTuplet = 0; // it was showing the selected note's tuplet
        Report(value ? "Note entry mode" : "Selection mode: the pen tray now changes the selected note — press N to enter notes again");
    }

    /// <summary>While entering notes: arms an accidental for the next one (choosing it again
    /// cancels it). In selection mode: changes the selected note straight away.</summary>
    [RelayCommand]
    private void SetAccidentalOverride(Accidental acc)
    {
        if (InputMode)
        {
            AccidentalOverride = AccidentalOverride == acc ? null : acc;
            return;
        }
        ChangeAccidental(acc);
    }

    private void ChangeAccidental(Accidental acc)
    {
        if (Editor is null || FindSelected() is not { } sel || sel.Note.Pitch is not { } pitch)
        {
            Report("Select a note first");
            return;
        }
        var changed = new Pitch(pitch.Name, acc, pitch.Octave);
        if (changed.MidiNumber is < 0 or > MaxMidi) { Report("That is outside the playable range"); return; }
        Editor.SetPitches(SelectedStaffId, sel.Measure.Number, sel.Note.Id, changed, sel.Note.ChordNotes.ToList());
        _ = _playback.PreviewNoteAsync(changed);
    }

    partial void OnAccidentalOverrideChanged(Accidental? value)
    {
        if (value is { } acc) Report($"{acc} armed for the next note");
    }

    /// <summary>Selects a duration by toolbar index (0 = whole … 5 = 32nd). Used by number-key shortcuts.</summary>
    public void SetDurationByIndex(int index) => SelectDuration(index switch
    {
        0 => NoteValue.Whole,
        1 => NoteValue.Half,
        3 => NoteValue.Eighth,
        4 => NoteValue.Sixteenth,
        5 => NoteValue.ThirtySecond,
        _ => NoteValue.Quarter
    });

    // ── Note entry ────────────────────────────────────────────────────

    /// <summary>
    /// Mouse entry. Straight above or below a note builds a chord; between two notes
    /// inserts; after the last note appends, continuing into the next empty measure.
    /// </summary>
    public void EnterNoteAtPosition(Guid staffId, int measureNumber, int staffPosition,
        Clef clef, KeySignature keySig, int insertIndex = int.MaxValue, Guid? chordNoteId = null, int? beat = null)
    {
        if (Editor is null || Staves.FirstOrDefault(s => s.Id == staffId) is not { } staff
            || staff.GetMeasure(measureNumber) is not { } measure) return;

        if (!InputMode)
        {
            SetSelection(staffId, measureNumber, null); // just move there
            return;
        }

        var written = StaffPositionCalculator.FromStaffPosition(staffPosition, clef, keySig);

        var line = measure.In(ActiveVoice);
        // On the beat of a tuplet's rest: that is the rest to replace.
        if (chordNoteId is { } restId && line.FindIndex(n => n.Id == restId && n.IsRest) is >= 0 and var restIndex)
        {
            Enter(staff, measure, restIndex, written, onlyIntoEmptyMeasure: true);
            return;
        }
        if (chordNoteId is { } chordId && !InputRest)
        {
            SetSelection(staffId, measureNumber, chordId);
            AddChordTone(ApplyAccidental(written));
            return;
        }

        // On the beat of a note in the other voice, which this voice has not reached yet.
        int? start = beat > measure.UsedIn(ActiveVoice) ? beat : null;
        Enter(staff, measure, Math.Min(insertIndex, line.Count), written, onlyIntoEmptyMeasure: true, start);
    }

    /// <summary>
    /// Keyboard note entry: enter a note by letter name after the caret. Chooses the
    /// octave nearest the preceding note and honours the key signature.
    /// </summary>
    public void EnterNoteByName(NoteName name)
    {
        if (Caret() is not var (staff, measure, index)) return;

        var clef = ScorePostProcessor.ClefAt(staff, measure.Number);
        var key  = ScorePostProcessor.KeyAt(Editor!.Score, staff, measure.Number);
        var before = measure.In(ActiveVoice).Take(index).LastOrDefault(n => n.Pitch is not null)
            ?? InOrder(staff).LastOrDefault(n => n.Measure.Number < measure.Number && n.Note.Pitch is not null).Note;
        var pitch = before?.Pitch is { } reference ? NearestPitch(name, reference)
            : BesideOtherVoice(measure, name) ?? new Pitch(name, Accidental.Natural, DefaultOctave(clef));

        Enter(staff, measure, index, InKey(pitch, key),
            onlyIntoEmptyMeasure: false);
    }

    /// <summary>Where the next typed or played note goes, or null (with a message) when
    /// notes cannot be entered right now.</summary>
    private (Staff Staff, Measure Measure, int Index)? Caret()
    {
        if (Editor is null || CurrentStaff is not { } staff) return null;
        if (!InputMode) { Report("Selection mode — press N to enter notes"); return null; }
        if (staff.GetMeasure(SelectedMeasure) is not { } measure) return null;
        var line = measure.In(ActiveVoice);
        int index = FindSelected() is { } sel ? sel.Measure.In(sel.Note.Voice).IndexOf(sel.Note) + 1
            : Math.Min(_caretIndex ?? line.Count, line.Count);
        return (staff, measure, index);
    }

    /// <summary>
    /// Piano-key entry: writes exactly the key that was pressed at the caret, or adds it to
    /// the selected note's chord. Returns false when nothing was written, so the caller can
    /// still let the key sound.
    /// </summary>
    public bool EnterPitch(Pitch key, bool asChord)
    {
        if (Caret() is not var (staff, measure, index)) return false;
        AccidentalOverride = null; // the key already says which pitch it is
        var pitch = SpellInKey(key.MidiNumber, ScorePostProcessor.KeyAt(Editor!.Score, staff, measure.Number));
        return asChord && FindSelected() is { Note.IsRest: false }
            ? AddChordTone(pitch)
            : Enter(staff, measure, index, pitch, onlyIntoEmptyMeasure: false);
    }

    /// <summary>Names a piano key the way the key signature would: the scale's own note if it
    /// has one there, otherwise a sharp in sharp keys and a flat in flat keys.</summary>
    private static Pitch SpellInKey(int midi, KeySignature key)
    {
        var accidentals = key.Fifths < 0
            ? new[] { Accidental.Natural, Accidental.Flat } : [Accidental.Natural, Accidental.Sharp];
        var spellings =
            from name in Enum.GetValues<NoteName>()
            from accidental in accidentals
            from octave in Enumerable.Range(midi / 12 - 2, 3)
            let pitch = new Pitch(name, accidental, octave)
            where pitch.MidiNumber == midi
            select pitch;
        return spellings.OrderByDescending(p => InKey(new Pitch(p.Name, Accidental.Natural, p.Octave), key) == p)
            .ThenBy(p => p.Accidental != Accidental.Natural).First();
    }

    /// <summary>Places the armed duration at an index, or explains why it cannot.
    /// Returns true if something was written.</summary>
    /// <param name="index">Position within the active voice.</param>
    /// <param name="start">A later beat to begin at, after the end of the voice; rests lead there.</param>
    private bool Enter(Staff staff, Measure measure, int index, Pitch written, bool onlyIntoEmptyMeasure, int? start = null)
    {
        int voice = ActiveVoice;
        var place = TupletPlace(measure, index);
        var ratio = ActiveTuplet > 0 ? TupletRatio.For(ActiveTuplet) : default;
        int needed = place is not null ? 0
            : ratio.IsTuplet ? (int)SelectedDuration.Value * ratio.Normal : SelectedDuration.Ticks;

        int room = start is { } tick ? measure.TimeSignature.TicksPerMeasure - tick : measure.RemainingIn(voice);
        if (needed > room)
        {
            if (start is not null || index < measure.In(voice).Count)
            {
                Report($"Measure {measure.Number} has no room for this duration");
                return false;
            }
            // At the end of a full measure: carry on in the next one.
            int next = measure.Number + 1;
            if (staff.GetMeasure(next) is { } following)
            {
                if (needed > following.RemainingIn(voice) || (onlyIntoEmptyMeasure && following.In(voice).Count > 0))
                {
                    Report($"Measure {measure.Number} is full");
                    return false;
                }
            }
            else if (needed <= measure.TimeSignature.TicksPerMeasure) Editor!.AddMeasures(measure.Number, 1);

            if (staff.GetMeasure(next) is not { } target || needed > target.RemainingIn(voice))
            {
                Report($"This duration does not fit in a {measure.TimeSignature} measure");
                return false;
            }
            (measure, index) = (target, 0);
        }

        var note = new Note { Voice = voice, Duration = SelectedDuration, Hand = SelectedHand };
        if (!InputRest) note.Pitch = ApplyAccidental(written);
        if (note.Pitch is { MidiNumber: < 0 or > MaxMidi })
        {
            Report("That is outside the playable range");
            return false;
        }

        if (place is not null)
        {
            if (!WriteInTuplet(staff, measure, place, note)) return false;
        }
        else if (start is { } beat) Editor!.AddNoteAt(staff.Id, measure.Number, beat, note, ratio);
        else if (ratio.IsTuplet) Editor!.AddTuplet(staff.Id, measure.Number, index, note, ratio);
        else Editor!.InsertNote(staff.Id, measure.Number, index, note);
        SetSelection(staff.Id, measure.Number, note.Id);
        DisarmPlayback();
        if (note.Pitch is { } entered) _ = _playback.PreviewNoteAsync(entered); // audible feedback
        return true;
    }

    /// <summary>
    /// Chord entry (Shift+letter): stacks a pitch onto the selected note, in the octave
    /// nearest to it. No-op with nothing selected or on a rest.
    /// </summary>
    public void AddPitchToSelectedNote(NoteName name)
    {
        if (Editor is null || !InputMode || CurrentStaff is not { } staff
            || FindSelected() is not { } sel || sel.Note.Pitch is not { } root) return;
        var key = ScorePostProcessor.KeyAt(Editor.Score, staff, sel.Measure.Number);
        AddChordTone(ApplyAccidental(InKey(NearestPitch(name, root), key)));
    }

    private bool AddChordTone(Pitch pitch)
    {
        if (FindSelected() is not { } sel || sel.Note.Pitch is not { } root) return false;
        if (sel.Note.ChordNotes.Append(root).Any(p => p.MidiNumber == pitch.MidiNumber)) return false; // already there
        if (pitch.MidiNumber is < 0 or > MaxMidi) { Report("That is outside the playable range"); return false; }
        Editor!.AddChordPitch(SelectedStaffId, sel.Measure.Number, sel.Note.Id, pitch);
        _ = _playback.PreviewNoteAsync(pitch);
        return true;
    }

    /// <summary>Uses up the armed accidental, if any.</summary>
    private Pitch ApplyAccidental(Pitch pitch)
    {
        if (AccidentalOverride is not { } acc) return pitch;
        AccidentalOverride = null;
        return new Pitch(pitch.Name, acc, pitch.Octave);
    }

    private static Pitch InKey(Pitch natural, KeySignature key) =>
        !key.AlteredNotes.Contains(natural.Name.ToString()) ? natural
            : new Pitch(natural.Name, key.Fifths > 0 ? Accidental.Sharp : Accidental.Flat, natural.Octave);

    private static int DefaultOctave(Clef clef) => clef.Type is ClefType.Bass or ClefType.Tenor ? 3 : 4;

    /// <summary>A voice's first note goes on its own side of what the other voice has in the
    /// measure: voice 1 above it, voice 2 below. Null if the other voice is silent.</summary>
    private Pitch? BesideOtherVoice(Measure measure, NoteName name)
    {
        var others = measure.In(ActiveVoice == 1 ? 2 : 1).Where(n => n.Pitch is not null)
            .SelectMany(n => n.ChordNotes.Prepend(n.Pitch!.Value)).ToList();
        if (others.Count == 0) return null;
        // Steps count letters, so accidentals don't matter here.
        static int Step(Pitch p) => p.Octave * 7 + (int)p.Name;
        int edge = ActiveVoice == 1 ? others.Max(Step) : others.Min(Step);
        int apart = ActiveVoice == 1 ? ((int)name - edge % 7 + 7) % 7 : -((edge % 7 - (int)name + 7) % 7);
        return new Pitch(name, Accidental.Natural, (edge + apart) / 7);
    }

    private static Pitch NearestPitch(NoteName name, Pitch reference) =>
        new[] { reference.Octave, reference.Octave - 1, reference.Octave + 1 }
            .Select(octave => new Pitch(name, Accidental.Natural, octave))
            .MinBy(p => Math.Abs(p.MidiNumber - reference.MidiNumber));

    /// <summary>Deletes the selection and steps back, so typing continues at the same spot.</summary>
    [RelayCommand]
    private void DeleteSelectedNote()
    {
        if (SelectedNoteIds.Count > 1) { DeleteAllSelected(); return; }
        if (Editor is null || FindSelected() is not { } sel) return;
        if (sel.Note is { IsRest: true, TupletGroup: { } group } && sel.Measure.TupletOf(group).Any(n => !n.IsRest))
        {
            string name = TupletName(sel.Note.Duration.Tuplet.Actual);
            Report($"This rest completes a {name}. To remove the {name}, delete its notes");
            return;
        }
        var line = sel.Measure.In(sel.Note.Voice);
        int index = line.IndexOf(sel.Note);
        Guid? previous = index > 0 ? line[index - 1].Id : null;
        Editor.DeleteNote(SelectedStaffId, sel.Measure.Number, sel.Note.Id);
        SetSelection(SelectedStaffId, sel.Measure.Number, previous, caretIndex: 0);
        DisarmPlayback();
    }

    // ── Slur and tie ──────────────────────────────────────────────────

    [RelayCommand]
    private void ToggleSlur() => EnteringSlur = !EnteringSlur;

    /// <summary>Abandons a slur in progress. Returns false if there was none.</summary>
    public bool CancelSlur()
    {
        if (!EnteringSlur) return false;
        _slurStart = null;
        EnteringSlur = false;
        Report("Slur cancelled");
        return true;
    }

    /// <summary>Turning slur entry on marks the start; turning it off, with another note
    /// selected, creates the slur. Works the same by mouse and by keyboard.</summary>
    partial void OnEnteringSlurChanged(bool value)
    {
        if (value)
        {
            _slurStart = FindSelected()?.Note.Id;
            Report(_slurStart is null ? "Slur: click the first note"
                : "Slur from the selected note: click the last note, or select it and press S");
            return;
        }

        var (start, end) = (_slurStart, SelectedNoteId);
        _slurStart = null;
        if (Editor is null || start is null || end is null || start == end || CurrentStaff is not { } staff) return;

        var notes = InOrder(staff);
        int a = notes.FindIndex(n => n.Note.Id == start), b = notes.FindIndex(n => n.Note.Id == end);
        if (a < 0 || b < 0) { Report("A slur must start and end on the same staff, in the same voice"); return; }
        if (a > b) (a, b) = (b, a);
        Editor.AddSlur(staff.Id, notes[a].Measure.Number, new Slur
        {
            StartNoteId = notes[a].Note.Id, StartMeasure = notes[a].Measure.Number,
            EndNoteId   = notes[b].Note.Id, EndMeasure   = notes[b].Measure.Number
        });
        Report("Slur added");
    }

    /// <summary>Ties the selected note to the next one, or removes that tie.</summary>
    [RelayCommand]
    private void ToggleTie()
    {
        if (Editor is null || CurrentStaff is not { } staff || FindSelected() is not { } sel || sel.Note.IsRest)
        {
            Report("Select the first of two notes to tie");
            return;
        }
        var notes = InOrder(staff);
        int index = notes.FindIndex(n => n.Note.Id == sel.Note.Id);
        bool canTie = index + 1 < notes.Count &&
            notes[index + 1].Note.Pitch?.MidiNumber == sel.Note.Pitch?.MidiNumber;
        if (!canTie)
        {
            Report("A tie needs the next note to have the same pitch");
            return;
        }
        Editor.SetTie(staff.Id, sel.Measure.Number, sel.Note.Id, !sel.Note.IsTiedTo);
    }

    // ── Markings ──────────────────────────────────────────────────────

    /// <summary>Sets an articulation on the selected note; choosing it again removes it.</summary>
    [RelayCommand]
    private void SetArticulation(Articulation art)
    {
        if (Editor is null || FindSelected() is not { } sel) { Report("Select a note first"); return; }
        Editor.SetArticulation(SelectedStaffId, sel.Measure.Number, sel.Note.Id,
            sel.Note.Articulation == art ? Articulation.None : art);
    }

    /// <summary>Adds a dynamic at the selected note, or at the start of the current measure.</summary>
    [RelayCommand]
    private void AddDynamic(DynamicLevel level)
    {
        if (Editor is null || CurrentStaff is not { } staff) return;
        Editor.AddDynamic(staff.Id, SelectedMeasure,
            new Dynamic { Level = level, TickOffset = FindSelected()?.Note.TickOffset ?? 0 });
    }

    /// <summary>Adds a crescendo or diminuendo from the selected note (or the start of the
    /// current measure) to the end of that measure.</summary>
    [RelayCommand]
    private void AddHairpin(HairpinType type)
    {
        if (Editor is null || CurrentStaff is not { } staff || staff.GetMeasure(SelectedMeasure) is not { } measure) return;
        Editor.AddHairpin(staff.Id, measure.Number, new Hairpin
        {
            Type = type, StartTick = FindSelected()?.Note.TickOffset ?? 0, EndTick = measure.TimeSignature.TicksPerMeasure
        });
    }

    // ── Score structure (acts at the selected measure) ────────────────
    // Parameters are strings where XAML supplies them: a plain CommandParameter="4" is a
    // string, and a RelayCommand<int> would throw on it.

    /// <summary>Adds empty measures at the end of the score.</summary>
    [RelayCommand]
    private void AddMeasures(string countText)
    {
        if (Editor is null || !int.TryParse(countText, out int count) || count < 1) return;
        Editor.AddMeasures(Editor.Score.TotalMeasures, count);
        MeasureRevealed?.Invoke(this, Editor.Score.TotalMeasures);
        Report($"Added {count} measure(s)");
    }

    /// <summary>Raised when a measure the user just created should be scrolled into view.</summary>
    public event EventHandler<int>? MeasureRevealed;

    /// <summary>Adds a new line of music under the last one, as many measures long.</summary>
    [RelayCommand]
    private void AddLine()
    {
        if (Editor is null) return;
        int last = Editor.Score.TotalMeasures;
        var line = LayoutResult?.Pages.LastOrDefault()?.Systems.LastOrDefault();
        int count = line is null ? DefaultLineMeasures : line.LastMeasure - line.FirstMeasure + 1;
        Editor.AddMeasures(last, count, onNewLine: true);
        MeasureRevealed?.Invoke(this, last + 1);
        Report($"Added a new line: measures {last + 1} to {last + count}");
    }

    private const int DefaultLineMeasures = 4;

    /// <summary>Starts a new line at the current measure, or joins it to the line above again.</summary>
    [RelayCommand]
    private void ToggleLineBreak()
    {
        if (Editor is null || CurrentStaff?.GetMeasure(SelectedMeasure) is not { } measure) return;
        if (measure.Number <= 1) { Report("Measure 1 already starts the first line"); return; }
        bool on = !measure.StartsNewLine;
        Editor.SetLineBreak(measure.Number, on);
        Report(on ? $"Measure {measure.Number} now starts a new line" : $"Line break removed at measure {measure.Number}");
    }

    [RelayCommand]
    private void InsertMeasure()
    {
        if (Editor is null) return;
        Editor.AddMeasures(SelectedMeasure, 1);
        Report($"Inserted a measure after measure {SelectedMeasure}");
    }

    [RelayCommand]
    private void DeleteMeasure()
    {
        if (Editor is null) return;
        if (Editor.Score.TotalMeasures <= 1) { Report("A score needs at least one measure"); return; }
        int number = SelectedMeasure;
        Editor.DeleteMeasure(number);
        Report($"Deleted measure {number}");
    }

    [RelayCommand]
    private void SetKeySignature(string fifthsText)
    {
        if (Editor is null || !int.TryParse(fifthsText, out int fifths) || fifths is < -7 or > 7) return;
        Editor.ChangeKeySignature(SelectedMeasure, new KeySignature(fifths, Mode.Major));
        Report($"Key signature changed from measure {SelectedMeasure}");
    }

    [RelayCommand]
    private void SetTimeSignature(string text)
    {
        var parts = text.Split('/');
        if (Editor is null || parts.Length != 2 || !int.TryParse(parts[0], out int num)
            || !int.TryParse(parts[1], out int den)) return;
        Report(Editor.ChangeTimeSignature(SelectedMeasure, new TimeSignature(num, den))
            ? $"Time signature changed to {text} from measure {SelectedMeasure}"
            : $"Some measures hold more than {text} allows — nothing was changed");
    }

    [RelayCommand]
    private void SetClef(ClefType type)
    {
        if (Editor is null || CurrentStaff is not { } staff) return;
        Editor.ChangeClef(staff.Id, SelectedMeasure, type switch
        {
            ClefType.Bass  => Clef.Bass,
            ClefType.Alto  => Clef.Alto,
            ClefType.Tenor => Clef.Tenor,
            _              => Clef.Treble
        });
        Report($"{type} clef from measure {SelectedMeasure}");
    }

    /// <summary>Transposes the whole score by a number of semitones (chromatic).</summary>
    [RelayCommand]
    private void Transpose(string semitonesText)
    {
        if (Editor is not null && int.TryParse(semitonesText, out int semitones) && !Editor.Transpose(semitones))
            Report("Some notes would leave the playable range — nothing was changed");
    }

    // ── Zoom ─────────────────────────────────────────────────────────

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Min(MaxZoom, Zoom * ZoomStep);
    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Max(MinZoom, Zoom / ZoomStep);
    [RelayCommand]
    private void ZoomReset() => Zoom = 1.0;

    partial void OnZoomChanged(double value) => RefreshLayout();
}
