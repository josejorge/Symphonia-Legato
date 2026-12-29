// File: ScoreEditor.Voices.cs
// Description: Editing two voices on one staff: starting one in the middle of a measure, and moving notes from one to the other.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.NotationEngine;

public sealed partial class ScoreEditor
{
    /// <summary>Writes a note, or a tuplet beginning with it, at a beat its voice has not
    /// reached yet. Rests fill the way there.</summary>
    public void AddNoteAt(Guid staffId, int measureNumber, int tick, Note note, TupletRatio ratio = default)
    {
        if (FindStaff(staffId)?.GetMeasure(measureNumber) is not { } measure) return;
        var scratch = new Measure();
        scratch.Notes.AddRange(measure.Notes);
        NoteSequencer.PadTo(scratch, tick, note.Voice);
        if (!ratio.IsTuplet) scratch.AddNote(note);
        else scratch.Notes.InsertRange(scratch.PlaceOf(note.Voice, int.MaxValue),
            Arrange([], (int)note.Duration.Value * ratio.Actual, 0, note, note.Duration.Plain(), ratio, Guid.NewGuid())!);
        ReplaceContents(staffId, measureNumber, $"Add {note} to measure {measureNumber}", scratch.Notes);
    }

    /// <summary>Moves a run of notes to the other voice, on the same beats. Rests take their
    /// place, except in a measure where voice 2 has nothing else left: it disappears there.</summary>
    /// <returns>The moved notes in order (none if that would cut a tuplet in two), and how many
    /// notes of the other voice they replaced.</returns>
    public (IReadOnlyList<Guid> Moved, int Replaced) MoveToVoice(Guid staffId, IReadOnlySet<Guid> noteIds, int voice)
    {
        if (FindStaff(staffId) is not { } staff || Passage.Copy(staff, noteIds) is not { } passage) return ([], 0);
        var start = staff.Measures.OrderBy(m => m.Number).First(m => m.Notes.Any(n => noteIds.Contains(n.Id)));
        var first = start.Notes.First(n => noteIds.Contains(n.Id));
        if (first.Voice == voice) return ([], 0);
        // A tuplet moves whole, so it is written from its own first note.
        int tick = first.TupletGroup is { } group ? start.TupletOf(group)[0].TickOffset : first.TickOffset;

        var (notes, slurs) = passage.Instantiate();
        var writer = new PassageWriter(staff, voice, start.Number, tick, notes);
        if (writer.SplitsTuplet) return ([], 0);
        PlaceSlurs(slurs, writer);

        var contents = writer.Contents.ToDictionary(c => c.Key, c => LeaveRests(c.Value, noteIds, first.Voice));
        Execute(new RewriteMeasuresCommand(staffId, $"Move {passage.NoteCount} note(s) to voice {voice}", contents, slurs));
        return (writer.Written, writer.Replaced);
    }

    /// <summary>A measure's notes with rests in the place of those that left a voice.</summary>
    private static List<Note> LeaveRests(List<Note> notes, IReadOnlySet<Guid> gone, int voice)
    {
        var left = new Measure();
        foreach (var run in notes.Where(n => n.Voice == voice).GroupBy(n => n.TupletGroup ?? n.Id))
        {
            // Copied, so the rest has an identity of its own and no slur can still point to it.
            var members = run.Select(n => gone.Contains(n.Id) ? n.ToRest().Copy() : n).ToList();
            bool emptyTuplet = members[0].TupletGroup is not null && members.All(n => n.IsRest)
                               && run.Any(n => gone.Contains(n.Id));
            if (!emptyTuplet)
            {
                members.ForEach(left.AddNote);
                continue;
            }
            // Nothing of the tuplet stayed: a plain rest of the same length will do.
            var scratch = new Measure();
            members.ForEach(scratch.AddNote);
            NoteSequencer.PadTo(left, left.UsedIn(voice) + scratch.UsedIn(voice), voice);
        }
        bool drop = voice == Measure.MaxVoices && left.Notes.All(n => n.IsRest);
        return [.. notes.Where(n => n.Voice != voice), .. drop ? [] : left.Notes];
    }

    private static void PlaceSlurs(List<Slur> slurs, PassageWriter writer)
    {
        foreach (var slur in slurs)
        {
            slur.StartMeasure = writer.MeasureOf[slur.StartNoteId];
            slur.EndMeasure   = writer.MeasureOf[slur.EndNoteId];
        }
    }
}
