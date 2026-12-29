// File: ScoreEditor.cs
// Description: Executes and undoes score-mutating commands, running PostProcess() after each to recompute beams/stems/accidentals.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 2.2.0

using Microsoft.Extensions.Logging;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.NotationEngine;

/// <summary>
/// Stateful score editor that wraps a <see cref="Score"/> and exposes
/// command-based mutation with full undo/redo support.
/// </summary>
public sealed partial class ScoreEditor
{
    private readonly ILogger<ScoreEditor> _logger;
    private readonly Stack<IScoreCommand> _undoStack = new();
    private readonly Stack<IScoreCommand> _redoStack = new();

    public Score Score { get; private set; }
    public bool IsDirty { get; private set; }
    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public event EventHandler? ScoreChanged;
    public event EventHandler<string>? CommandExecuted;

    public ScoreEditor(Score score, ILogger<ScoreEditor> logger)
    {
        Score = score;
        _logger = logger;
        PostProcess(); // a freshly loaded file carries no derived notation state
    }

    public void Execute(IScoreCommand command)
    {
        command.Execute(Score);
        _undoStack.Push(command);
        _redoStack.Clear();
        IsDirty = true;
        PostProcess();
        _logger.LogDebug("Executed: {Command}", command.Description);
        ScoreChanged?.Invoke(this, EventArgs.Empty);
        CommandExecuted?.Invoke(this, command.Description);
    }

    /// <summary>Re-derives beams, stems, accidentals and staff positions. Runs after every
    /// mutation, undo and redo included.</summary>
    private void PostProcess() => ScorePostProcessor.Process(Score);

    public void Undo()
    {
        if (!CanUndo) return;
        var command = _undoStack.Pop();
        command.Undo(Score);
        PostProcess();
        _redoStack.Push(command);
        IsDirty = true;
        _logger.LogDebug("Undone: {Command}", command.Description);
        ScoreChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Redo()
    {
        if (!CanRedo) return;
        var command = _redoStack.Pop();
        command.Execute(Score);
        PostProcess();
        _undoStack.Push(command);
        IsDirty = true;
        _logger.LogDebug("Redone: {Command}", command.Description);
        ScoreChanged?.Invoke(this, EventArgs.Empty);
    }

    public void MarkSaved() => IsDirty = false;

    /// <summary>
    /// Marks the score dirty and raises <see cref="ScoreChanged"/> without pushing an
    /// undo entry. For continuous session/mixing controls (mixer volume/pan/mute/solo)
    /// that mutate persisted <see cref="Staff"/> properties directly but shouldn't flood
    /// the undo stack the way a discrete notation edit does — the same treatment Zoom
    /// already gets by never going through <see cref="Execute"/> at all.
    /// </summary>
    public void MarkDirty()
    {
        IsDirty = true;
        ScoreChanged?.Invoke(this, EventArgs.Empty);
    }

    // ── Convenience factory methods ────────────────────────────────────

    public void AddNote(Guid staffId, int measureNumber, Note note) =>
        Execute(new AddNoteCommand(staffId, measureNumber, note));

    /// <summary>Inserts a note before position <paramref name="index"/> in the measure.</summary>
    public void InsertNote(Guid staffId, int measureNumber, int index, Note note) =>
        Execute(new AddNoteCommand(staffId, measureNumber, note, index));

    public void SetPitches(Guid staffId, int measureNumber, Guid noteId, Pitch pitch, IReadOnlyList<Pitch> chordNotes) =>
        Execute(new SetPitchesCommand(staffId, measureNumber, noteId, pitch, chordNotes));

    public void SetTie(Guid staffId, int measureNumber, Guid noteId, bool tied) =>
        Execute(new SetTieCommand(staffId, measureNumber, noteId, tied));

    /// <summary>Stacks an extra pitch onto an existing note (chord entry). No-op if the
    /// note is a rest or already has that pitch — see <see cref="AddChordPitchCommand"/>.</summary>
    public void AddChordPitch(Guid staffId, int measureNumber, Guid noteId, Pitch pitch) =>
        Execute(new AddChordPitchCommand(staffId, measureNumber, noteId, pitch));

    /// <summary>Deletes a note and moves later ones up. In a tuplet it becomes a rest instead,
    /// see <see cref="DeleteNotes"/>.</summary>
    public void DeleteNote(Guid staffId, int measureNumber, Guid noteId)
    {
        if (FindStaff(staffId)?.GetMeasure(measureNumber)?.Notes.Find(n => n.Id == noteId)?.TupletGroup is not null)
            DeleteNotes(staffId, new HashSet<Guid> { noteId });
        else Execute(new DeleteNoteCommand(staffId, measureNumber, noteId));
    }

    // ── Several notes at once ─────────────────────────────────────────

    /// <summary>
    /// Changes how long a note or rest lasts. Everything else in the measure stays on its
    /// beat: a shorter note leaves a rest before the next one, a longer one takes the place
    /// of what follows.
    /// </summary>
    /// <returns>How many notes were replaced, or null (nothing changed) if the new length
    /// would cross the bar line, or the end of the note's tuplet.</returns>
    public int? ChangeDuration(Guid staffId, int measureNumber, Guid noteId, Duration duration)
    {
        if (FindStaff(staffId) is not { } staff || staff.GetMeasure(measureNumber) is not { } measure
            || measure.Notes.Find(n => n.Id == noteId) is not { } note) return null;
        if (note.TupletGroup is not null)
        {
            var member = note.Copy(keepId: true);
            member.Duration = duration;
            return SetInTuplet(staffId, measureNumber, noteId, member);
        }
        if (note.TickOffset + duration.Ticks > measure.TimeSignature.TicksPerMeasure) return null;
        var changed = note.Copy(keepId: true);
        changed.Duration = duration;
        var writer = new PassageWriter(staff, measureNumber, note.TickOffset, [changed]);
        Execute(new RewriteMeasuresCommand(staffId, $"Change {note} to {duration}", writer.Contents));
        return writer.Replaced;
    }

    /// <summary>Writes a copied passage over a staff from a beat, adding measures at the end
    /// if it needs them. Nothing is pasted where that would cut a tuplet in two.</summary>
    /// <returns>The pasted notes and rests in order (none if refused), and how many notes they replaced.</returns>
    public (IReadOnlyList<Guid> Pasted, int Replaced) Paste(Guid staffId, int measureNumber, int tick, Passage passage)
    {
        if (FindStaff(staffId) is not { } staff) return ([], 0);
        var (notes, slurs) = passage.Instantiate();
        var writer = new PassageWriter(staff, measureNumber, tick, notes);
        if (writer.SplitsTuplet) return ([], 0);
        foreach (var slur in slurs)
        {
            slur.StartMeasure = writer.MeasureOf[slur.StartNoteId];
            slur.EndMeasure   = writer.MeasureOf[slur.EndNoteId];
        }
        Execute(new RewriteMeasuresCommand(staffId, $"Paste {passage.NoteCount} note(s)", writer.Contents, slurs));
        return (writer.Written, writer.Replaced);
    }

    /// <summary>Deletes several notes in one step; later notes in their measures move up,
    /// as when deleting a single note. A note in a tuplet becomes a rest, so the others keep
    /// their beat; the tuplet goes when no note is left in it.</summary>
    public void DeleteNotes(Guid staffId, IReadOnlySet<Guid> noteIds) =>
        Rewrite(staffId, noteIds, $"Delete {noteIds.Count} note(s)", (measure, note) =>
            note.TupletGroup is { } group && measure.TupletOf(group).Any(n => !n.IsRest && !noteIds.Contains(n.Id))
                ? note.ToRest() : null, removeSilentTuplets: true);

    /// <summary>Replaces several notes in one step. <paramref name="change"/> receives a copy
    /// it may alter; returning null removes the note.</summary>
    public void ChangeNotes(Guid staffId, IReadOnlySet<Guid> noteIds, string description, Func<Measure, Note, Note?> change) =>
        Rewrite(staffId, noteIds, description, change);

    private void Rewrite(Guid staffId, IReadOnlySet<Guid> noteIds, string description, Func<Measure, Note, Note?> change,
        bool removeSilentTuplets = false)
    {
        var contents = (FindStaff(staffId)?.Measures ?? [])
            .Where(m => m.Notes.Any(n => noteIds.Contains(n.Id)))
            .ToDictionary(m => m.Number, m => m.Notes
                .Select(n => noteIds.Contains(n.Id) ? change(m, n.Copy(keepId: true)) : n).OfType<Note>().ToList());
        if (removeSilentTuplets)
            foreach (var notes in contents.Values)
            {
                // Rests of a tuplet that just lost its last note. Tuplets nobody touched stay.
                var touched = notes.Where(n => n.TupletGroup is not null).GroupBy(n => n.TupletGroup)
                    .Where(g => g.All(n => n.IsRest)).Select(g => g.Key).ToHashSet();
                touched.IntersectWith(FindStaff(staffId)!.Measures.SelectMany(m => m.Notes)
                    .Where(n => noteIds.Contains(n.Id)).Select(n => n.TupletGroup));
                notes.RemoveAll(n => n.TupletGroup is not null && touched.Contains(n.TupletGroup));
            }
        if (contents.Count > 0) Execute(new RewriteMeasuresCommand(staffId, description, contents));
    }

    private Staff? FindStaff(Guid staffId) =>
        Score.Parts.SelectMany(p => p.Staves).FirstOrDefault(s => s.Id == staffId);

    /// <summary>Changes the meter from a measure onward. Returns false, changing nothing,
    /// if an affected measure already holds more music than the new meter allows.</summary>
    public bool ChangeTimeSignature(int measureNumber, TimeSignature timeSig)
    {
        if (ChangeTimeSignatureCommand.Affected(Score, measureNumber)
            .Any(m => m.UsedTicks > timeSig.TicksPerMeasure)) return false;
        Execute(new ChangeTimeSignatureCommand(measureNumber, timeSig));
        return true;
    }

    public void ChangeClef(Guid staffId, int measureNumber, Clef clef) =>
        Execute(new ChangeClefCommand(staffId, measureNumber, clef));

    public void ChangeKeySignature(int measureNumber, KeySignature keySig) =>
        Execute(new ChangeKeySignatureCommand(measureNumber, keySig));

    /// <summary>Adds empty measures; with <paramref name="onNewLine"/> they begin a new line.</summary>
    public void AddMeasures(int afterMeasure, int count, bool onNewLine = false) =>
        Execute(new AddMeasuresCommand(afterMeasure, count, onNewLine));

    /// <summary>Starts a new line of music at a measure, or removes that line break.</summary>
    public void SetLineBreak(int measureNumber, bool startsNewLine) =>
        Execute(new SetLineBreakCommand(measureNumber, startsNewLine));

    /// <summary>Sets the bar line before a measure, on every staff.</summary>
    public void SetStartBarline(int measureNumber, BarlineType type) =>
        Execute(new MeasureMarksCommand($"Bar line before measure {measureNumber}", measureNumber, measureNumber, m => m.StartBarline = type));

    /// <summary>Sets the bar line after a measure, on every staff.</summary>
    public void SetEndBarline(int measureNumber, BarlineType type) =>
        Execute(new MeasureMarksCommand($"Bar line after measure {measureNumber}", measureNumber, measureNumber, m => m.EndBarline = type));

    /// <summary>Marks measures as an ending played only on the given times through; no numbers
    /// removes it. <paramref name="closeWithRepeat"/> also ends them with a repeat sign.</summary>
    public void SetEnding(int first, int last, IReadOnlyList<int> times, bool closeWithRepeat) =>
        Execute(new MeasureMarksCommand($"Ending over measures {first}-{last}", first, last, m =>
        {
            m.Endings = times;
            if (closeWithRepeat && m.Number == last) m.EndBarline = BarlineType.RepeatEnd;
        }));

    public void DeleteMeasure(int measureNumber) =>
        Execute(new DeleteMeasureCommand(measureNumber));

    /// <summary>Transposes every note in the score by <paramref name="semitones"/> (chromatic).
    /// Whole-score only — there's no multi-note selection to transpose a range yet
    /// (see docs/TODO.md).</summary>
    /// <returns>False, changing nothing, if any note would leave the MIDI range 0–127.</returns>
    public bool Transpose(int semitones)
    {
        bool outOfRange = Score.Parts.SelectMany(p => p.Staves).SelectMany(s => s.Measures)
            .SelectMany(m => m.Notes)
            .SelectMany(n => n.Pitch is { } p ? n.ChordNotes.Prepend(p) : n.ChordNotes)
            .Any(p => p.MidiNumber + semitones is < 0 or > 127);
        if (outOfRange) return false;
        Execute(new TransposeScoreCommand(semitones));
        return true;
    }

    // ── Notation helpers ──────────────────────────────────────────────

    public void AddDynamic(Guid staffId, int measureNumber, Dynamic dynamic) =>
        Execute(new AddDynamicCommand(staffId, measureNumber, dynamic));

    public void AddHairpin(Guid staffId, int measureNumber, Hairpin hairpin) =>
        Execute(new AddHairpinCommand(staffId, measureNumber, hairpin));

    public void AddSlur(Guid staffId, int measureNumber, Slur slur) =>
        Execute(new AddSlurCommand(staffId, measureNumber, slur));

    public void AddTempoMarking(int measureNumber, TempoMarking tempo) =>
        Execute(new AddTempoMarkingCommand(measureNumber, tempo));

    public void AddLyric(Guid staffId, int measureNumber, Guid noteId, Lyric lyric) =>
        Execute(new AddLyricCommand(staffId, measureNumber, noteId, lyric));

    public void SetArticulation(Guid staffId, int measureNumber, Guid noteId, Articulation articulation) =>
        Execute(new SetArticulationCommand(staffId, measureNumber, noteId, articulation));

    public void SetHand(Guid staffId, int measureNumber, Guid noteId, Hand hand) =>
        Execute(new SetHandCommand(staffId, measureNumber, noteId, hand));
}
