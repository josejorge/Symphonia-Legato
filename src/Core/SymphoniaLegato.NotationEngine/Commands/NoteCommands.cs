// File: NoteCommands.cs
// Description: IScoreCommand implementations for note entry, deletion, and duration/pitch edits.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 2.2.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.NotationEngine;

/// <summary>Adds a note at the end of a measure, or at <paramref name="index"/> if given.</summary>
internal sealed class AddNoteCommand(Guid staffId, int measureNumber, Note note, int? index = null) : IScoreCommand
{
    public string Description => $"Add {note} to measure {measureNumber}";

    public void Execute(Score score)
    {
        var measure = FindMeasure(score);
        measure?.InsertNote(index ?? int.MaxValue, note);
    }

    public void Undo(Score score)
    {
        var measure = FindMeasure(score);
        measure?.Notes.RemoveAll(n => n.Id == note.Id);
        measure?.RecalculateOffsets();
    }

    private Measure? FindMeasure(Score score) =>
        score.Parts
             .SelectMany(p => p.Staves)
             .FirstOrDefault(s => s.Id == staffId)
             ?.GetMeasure(measureNumber);
}

internal sealed class DeleteNoteCommand(Guid staffId, int measureNumber, Guid noteId) : IScoreCommand
{
    private Note? _deletedNote;
    private int _index; // so undo puts it back where it was, not at the end

    public string Description => $"Delete note {noteId} from measure {measureNumber}";

    public void Execute(Score score)
    {
        var measure = FindMeasure(score);
        if (measure is null) return;
        _deletedNote = measure.Notes.Find(n => n.Id == noteId);
        if (_deletedNote is null) return;
        _index = measure.In(_deletedNote.Voice).IndexOf(_deletedNote);
        measure.Notes.Remove(_deletedNote);
        measure.RecalculateOffsets(); // close the gap
    }

    public void Undo(Score score)
    {
        if (_deletedNote is null) return;
        var measure = FindMeasure(score);
        measure?.InsertNote(_index, _deletedNote);
    }

    private Measure? FindMeasure(Score score) =>
        score.Parts
             .SelectMany(p => p.Staves)
             .FirstOrDefault(s => s.Id == staffId)
             ?.GetMeasure(measureNumber);
}

/// <summary>Stacks an extra pitch onto an existing note, turning it into (or extending) a
/// chord. No-op if the target note is a rest or already contains that exact pitch —
/// callers should check <see cref="Note.IsRest"/> themselves for user feedback, but the
/// command stays defensive since undo/redo can replay against a since-changed score.</summary>
internal sealed class AddChordPitchCommand(Guid staffId, int measureNumber, Guid noteId, Pitch pitch) : IScoreCommand
{
    private bool _added;

    public string Description => $"Add chord pitch {pitch} to note {noteId}";

    public void Execute(Score score)
    {
        var note = FindNote(score);
        if (note is null || note.IsRest) { _added = false; return; }
        if (note.Pitch == pitch || note.ChordNotes.Contains(pitch)) { _added = false; return; }
        note.ChordNotes.Add(pitch);
        _added = true;
    }

    public void Undo(Score score)
    {
        if (!_added) return;
        var note = FindNote(score);
        note?.ChordNotes.Remove(pitch);
    }

    private Note? FindNote(Score score) =>
        score.Parts.SelectMany(p => p.Staves)
             .FirstOrDefault(s => s.Id == staffId)
             ?.GetMeasure(measureNumber)
             ?.Notes.FirstOrDefault(n => n.Id == noteId);
}

/// <summary>Transposes every note (and chord note) across the whole score by a fixed number
/// of semitones. Chromatic, not diatonic — <see cref="Pitch.FromMidi"/> always spells a black
/// key with a sharp, so a flat-spelled note transposed and then transposed back will come back
/// with its original spelling restored from a snapshot, not by re-deriving it from the MIDI
/// number (which would silently turn flats into sharps — see <see cref="Undo"/>).</summary>
internal sealed class TransposeScoreCommand(int semitones) : IScoreCommand
{
    private readonly Dictionary<Guid, (Pitch? Pitch, List<Pitch> ChordNotes)> _original = new();

    public string Description => $"Transpose score by {semitones:+0;-0;0} semitone(s)";

    public void Execute(Score score)
    {
        _original.Clear();
        foreach (var note in AllNotes(score))
        {
            _original[note.Id] = (note.Pitch, [.. note.ChordNotes]);
            if (note.Pitch is { } pitch)
                note.Pitch = Pitch.FromMidi(pitch.MidiNumber + semitones);
            for (int i = 0; i < note.ChordNotes.Count; i++)
                note.ChordNotes[i] = Pitch.FromMidi(note.ChordNotes[i].MidiNumber + semitones);
        }
    }

    public void Undo(Score score)
    {
        foreach (var note in AllNotes(score))
        {
            if (!_original.TryGetValue(note.Id, out var orig)) continue;
            note.Pitch = orig.Pitch;
            note.ChordNotes.Clear();
            note.ChordNotes.AddRange(orig.ChordNotes);
        }
    }

    private static IEnumerable<Note> AllNotes(Score score) =>
        score.Parts.SelectMany(p => p.Staves).SelectMany(s => s.Measures).SelectMany(m => m.Notes);
}

/// <summary>Moves a note, with any chord pitches, by diatonic steps or octaves.</summary>
internal sealed class SetPitchesCommand(Guid staffId, int measureNumber, Guid noteId,
    Pitch pitch, IReadOnlyList<Pitch> chordNotes) : IScoreCommand
{
    private Pitch? _oldPitch;
    private List<Pitch> _oldChord = [];

    public string Description => $"Change pitch to {pitch}";

    public void Execute(Score score)
    {
        if (FindNote(score) is not { } note) return;
        _oldPitch = note.Pitch;
        _oldChord = [.. note.ChordNotes];
        Apply(note, pitch, chordNotes);
    }

    public void Undo(Score score)
    {
        if (FindNote(score) is { } note) Apply(note, _oldPitch, _oldChord);
    }

    private static void Apply(Note note, Pitch? root, IReadOnlyList<Pitch> chord)
    {
        note.Pitch = root;
        note.ChordNotes.Clear();
        note.ChordNotes.AddRange(chord);
    }

    private Note? FindNote(Score score) =>
        score.Parts.SelectMany(p => p.Staves).FirstOrDefault(s => s.Id == staffId)
             ?.GetMeasure(measureNumber)?.Notes.FirstOrDefault(n => n.Id == noteId);
}

/// <summary>Marks a note as tied (or not) to the note that follows it.</summary>
internal sealed class SetTieCommand(Guid staffId, int measureNumber, Guid noteId, bool tied) : IScoreCommand
{
    private bool _previous;

    public string Description => tied ? "Add tie" : "Remove tie";

    public void Execute(Score score)
    {
        if (FindNote(score) is not { } note) return;
        _previous = note.IsTiedTo;
        note.IsTiedTo = tied;
    }

    public void Undo(Score score)
    {
        if (FindNote(score) is { } note) note.IsTiedTo = _previous;
    }

    private Note? FindNote(Score score) =>
        score.Parts.SelectMany(p => p.Staves).FirstOrDefault(s => s.Id == staffId)
             ?.GetMeasure(measureNumber)?.Notes.FirstOrDefault(n => n.Id == noteId);
}

/// <summary>Changes the meter from a measure onward, up to the next measure that already
/// had a different meter — a time signature holds until the next one.</summary>
internal sealed class ChangeTimeSignatureCommand(int measureNumber, TimeSignature newTimeSig) : IScoreCommand
{
    private readonly Dictionary<Guid, TimeSignature> _previous = new(); // keyed by measure id
    private TimeSignature _previousInitial;

    public string Description => $"Change time signature to {newTimeSig} at measure {measureNumber}";

    public void Execute(Score score)
    {
        _previous.Clear();
        _previousInitial = score.InitialTimeSignature;
        foreach (var measure in Affected(score, measureNumber).ToList())
        {
            _previous[measure.Id] = measure.TimeSignature;
            measure.TimeSignature = newTimeSig;
        }
        if (measureNumber <= 1) score.InitialTimeSignature = newTimeSig;
    }

    public void Undo(Score score)
    {
        score.InitialTimeSignature = _previousInitial;
        foreach (var measure in score.Parts.SelectMany(p => p.Staves).SelectMany(s => s.Measures))
            if (_previous.TryGetValue(measure.Id, out var old)) measure.TimeSignature = old;
    }

    /// <summary>Every measure, on every staff, that a change at this point would touch.</summary>
    internal static IEnumerable<Measure> Affected(Score score, int fromMeasure)
    {
        foreach (var staff in score.Parts.SelectMany(p => p.Staves))
        {
            if (staff.GetMeasure(fromMeasure)?.TimeSignature is not { } current) continue;
            foreach (var m in staff.Measures.Where(m => m.Number >= fromMeasure).OrderBy(m => m.Number)
                         .TakeWhile(m => m.TimeSignature == current))
                yield return m;
        }
    }
}

internal sealed class ChangeKeySignatureCommand(int measureNumber, KeySignature newKeySig) : IScoreCommand
{
    // Null is a real value here ("no change at this measure"), so keep one entry per staff.
    private readonly Dictionary<Guid, KeySignature?> _previous = new();

    public string Description => $"Change key signature to {newKeySig} at measure {measureNumber}";

    public void Execute(Score score)
    {
        _previous.Clear();
        foreach (var staff in score.Parts.SelectMany(p => p.Staves))
        {
            var measure = staff.GetMeasure(measureNumber);
            if (measure is null) continue;
            _previous[staff.Id] = measure.KeySignatureChange;
            measure.KeySignatureChange = newKeySig;
        }
    }

    public void Undo(Score score)
    {
        foreach (var staff in score.Parts.SelectMany(p => p.Staves))
            if (_previous.TryGetValue(staff.Id, out var old) && staff.GetMeasure(measureNumber) is { } measure)
                measure.KeySignatureChange = old;
    }
}

/// <summary>Changes one staff's clef from a measure onward. Pitches stay the same; the
/// notes move on the staff.</summary>
internal sealed class ChangeClefCommand(Guid staffId, int measureNumber, Clef clef) : IScoreCommand
{
    private Clef? _previousChange;
    private Clef _previousDefault;

    public string Description => $"Change clef to {clef.Type} at measure {measureNumber}";

    public void Execute(Score score)
    {
        if (Find(score) is not { } staff || staff.GetMeasure(measureNumber) is not { } measure) return;
        _previousChange  = measure.ClefChange;
        _previousDefault = staff.DefaultClef;
        // At the very start the clef belongs to the staff itself, not to a "change".
        if (measureNumber <= 1) { staff.DefaultClef = clef; measure.ClefChange = null; }
        else measure.ClefChange = clef;
    }

    public void Undo(Score score)
    {
        if (Find(score) is not { } staff || staff.GetMeasure(measureNumber) is not { } measure) return;
        staff.DefaultClef  = _previousDefault;
        measure.ClefChange = _previousChange;
    }

    private Staff? Find(Score score) =>
        score.Parts.SelectMany(p => p.Staves).FirstOrDefault(s => s.Id == staffId);
}

internal sealed class AddMeasuresCommand(int afterMeasure, int count, bool onNewLine = false) : IScoreCommand
{
    public string Description => $"Add {count} measure(s) after measure {afterMeasure}";

    public void Execute(Score score)
    {
        var timeSig = GetTimeSigAt(score, afterMeasure);
        foreach (var staff in score.Parts.SelectMany(p => p.Staves))
        {
            // Shift existing measures up
            foreach (var m in staff.Measures.Where(m => m.Number > afterMeasure))
                m.Number += count;

            for (int i = 1; i <= count; i++)
                staff.GetOrAddMeasure(afterMeasure + i, timeSig).StartsNewLine = onNewLine && i == 1;
        }
    }

    public void Undo(Score score)
    {
        foreach (var staff in score.Parts.SelectMany(p => p.Staves))
        {
            staff.Measures.RemoveAll(m => m.Number > afterMeasure && m.Number <= afterMeasure + count);
            foreach (var m in staff.Measures.Where(m => m.Number > afterMeasure + count))
                m.Number -= count;
        }
    }

    private static TimeSignature GetTimeSigAt(Score score, int measureNumber)
    {
        var staff = score.Parts.SelectMany(p => p.Staves).FirstOrDefault();
        return staff?.GetMeasure(measureNumber)?.TimeSignature ?? score.InitialTimeSignature;
    }
}

/// <summary>Turns the line break before a measure on or off, on every staff.</summary>
internal sealed class SetLineBreakCommand(int measureNumber, bool startsNewLine) : IScoreCommand
{
    private readonly List<Measure> _changed = [];

    public string Description => startsNewLine
        ? $"Start a new line at measure {measureNumber}" : $"Remove the line break at measure {measureNumber}";

    public void Execute(Score score)
    {
        _changed.Clear();
        _changed.AddRange(score.Parts.SelectMany(p => p.Staves).Select(s => s.GetMeasure(measureNumber))
            .OfType<Measure>().Where(m => m.StartsNewLine != startsNewLine));
        foreach (var m in _changed) m.StartsNewLine = startsNewLine;
    }

    public void Undo(Score score)
    {
        foreach (var m in _changed) m.StartsNewLine = !startsNewLine;
    }
}

internal sealed class DeleteMeasureCommand(int measureNumber) : IScoreCommand
{
    private readonly Dictionary<Guid, Measure> _deleted = new();
    /// <summary>Measures that took over the deleted one's line break, for undo.</summary>
    private readonly List<Measure> _inheritedBreak = [];

    public string Description => $"Delete measure {measureNumber}";

    public void Execute(Score score)
    {
        _inheritedBreak.Clear();
        foreach (var staff in score.Parts.SelectMany(p => p.Staves))
        {
            var m = staff.GetMeasure(measureNumber);
            if (m is not null)
            {
                // Deleting the first measure of a line must not merge that line into the one above.
                if (m.StartsNewLine && staff.GetMeasure(measureNumber + 1) is { StartsNewLine: false } next)
                {
                    next.StartsNewLine = true;
                    _inheritedBreak.Add(next);
                }
                _deleted[staff.Id] = m;
                staff.Measures.Remove(m);
            }
            foreach (var rem in staff.Measures.Where(x => x.Number > measureNumber))
                rem.Number--;
        }
    }

    public void Undo(Score score)
    {
        foreach (var staff in score.Parts.SelectMany(p => p.Staves))
        {
            if (!_deleted.TryGetValue(staff.Id, out var m)) continue;
            foreach (var next in _inheritedBreak.Where(staff.Measures.Contains)) next.StartsNewLine = false;
            foreach (var rem in staff.Measures.Where(x => x.Number >= measureNumber))
                rem.Number++;
            staff.Measures.Add(m);
            staff.Measures.Sort((a, b) => a.Number.CompareTo(b.Number));
        }
    }
}
