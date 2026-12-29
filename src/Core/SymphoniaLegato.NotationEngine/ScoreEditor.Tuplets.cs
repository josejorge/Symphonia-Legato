// File: ScoreEditor.Tuplets.cs
// Description: Editing triplets and other tuplets: creating, filling, changing and removing them.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.NotationEngine;

/// <summary>
/// A tuplet is created complete: the notes still to come are rests, which are then replaced.
/// The measure therefore always adds up, and nothing can be inserted into the middle of one.
/// </summary>
public sealed partial class ScoreEditor
{
    /// <summary>Inserts a new tuplet whose first note is given and whose other notes are rests.
    /// The note's value (dots aside) is the tuplet's unit, e.g. an eighth for eighth triplets.</summary>
    public void AddTuplet(Guid staffId, int measureNumber, int index, Note first, TupletRatio ratio)
    {
        if (FindStaff(staffId)?.GetMeasure(measureNumber) is not { } measure) return;
        var unit = first.Duration.Value;
        var members = Arrange([], (int)unit * ratio.Actual, 0, first, first.Duration.Plain(), ratio, Guid.NewGuid());
        var notes = measure.Notes.ToList();
        notes.InsertRange(measure.PlaceOf(first.Voice, index), members!);
        ReplaceContents(staffId, measureNumber, $"Add {ratio} tuplet to measure {measureNumber}", notes);
    }

    /// <summary>Puts a note in the place of one member of a tuplet. If it is shorter a rest
    /// fills the gap; if it is longer it takes the place of what follows.</summary>
    /// <returns>How many other notes were replaced, or null (nothing changed) if the note
    /// would reach past the end of the tuplet.</returns>
    public int? SetInTuplet(Guid staffId, int measureNumber, Guid memberId, Note note)
    {
        if (FindStaff(staffId)?.GetMeasure(measureNumber) is not { } measure
            || measure.Notes.Find(n => n.Id == memberId) is not { TupletGroup: { } group } member) return null;
        note.Voice = member.Voice;
        var before = measure.TupletOf(group);
        int at = before.TakeWhile(n => n != member).Sum(n => n.Duration.WrittenTicks);
        var after = Arrange(before, before.Sum(n => n.Duration.WrittenTicks), at, note, note.Duration.Plain(), member.Duration.Tuplet, group);
        if (after is null) return null;

        var kept = after.Select(n => n.Id).Append(memberId).ToHashSet();
        Exchange(staffId, measure, before, after, $"Write {note} in a tuplet");
        return before.Count(n => !n.IsRest && !kept.Contains(n.Id));
    }

    /// <summary>Divides a note or rest into a tuplet of the same total length: a quarter becomes
    /// three triplet eighths, the first with its pitch and the others rests.</summary>
    /// <returns>False, changing nothing, if its length cannot be divided that way.</returns>
    public bool MakeTuplet(Guid staffId, int measureNumber, Guid noteId, TupletRatio ratio)
    {
        if (FindStaff(staffId)?.GetMeasure(measureNumber) is not { } measure
            || measure.Notes.Find(n => n.Id == noteId) is not { TupletGroup: null } note) return false;
        var unit = (NoteValue)(note.Duration.Ticks / ratio.Normal);
        if (note.Duration.Ticks % ratio.Normal != 0 || !Enum.IsDefined(unit)) return false;
        var first = note.Copy(keepId: true);
        first.IsTiedTo = false; // a rest follows now
        var members = Arrange([], (int)unit * ratio.Actual, 0, first, new Duration(unit), ratio, Guid.NewGuid())!;
        Exchange(staffId, measure, [note], members, $"Divide {note} into a {ratio} tuplet");
        return true;
    }

    /// <summary>Replaces a whole tuplet by its first sounding note, lasting as long as the
    /// tuplet did.</summary>
    /// <returns>How many other notes were removed.</returns>
    public int RemoveTuplet(Guid staffId, int measureNumber, Guid memberId)
    {
        if (FindStaff(staffId)?.GetMeasure(measureNumber) is not { } measure
            || measure.Notes.Find(n => n.Id == memberId)?.TupletGroup is not { } group) return 0;
        var members = measure.TupletOf(group);
        var note = (members.Find(n => !n.IsRest) ?? members[0]).Copy(keepId: true);
        note.TupletGroup = null;
        note.IsTiedTo = members[^1].Id == note.Id && note.IsTiedTo;
        var scratch = new Measure();
        NoteSequencer.Place(scratch, note, 0, measure.EndOf(members[^1]) - members[0].TickOffset);
        Exchange(staffId, measure, members, scratch.Notes, "Remove tuplet");
        return members.Count(n => !n.IsRest && n.Id != note.Id);
    }

    /// <summary>Works out a tuplet's contents with a note written at a position. Everything is
    /// measured in written lengths, where the arithmetic is the same as in a plain measure.</summary>
    /// <returns>New notes throughout, or null if the note does not fit.</returns>
    private static List<Note>? Arrange(List<Note> old, int length, int at, Note note, Duration duration, TupletRatio ratio, Guid group)
    {
        int end = at + duration.WrittenTicks;
        if (end > length) return null;

        var scratch = new Measure();
        void Add(Note source, Duration written)
        {
            source.Duration = written;
            scratch.AddNote(source);
        }

        int start = 0;
        bool placed = false;
        foreach (var member in old)
        {
            int next = start + member.Duration.WrittenTicks;
            if (next <= at) Add(member.Copy(keepId: true), member.Duration.Plain());
            else if (start >= end)
            {
                if (!placed) { NoteSequencer.PadTo(scratch, at, note.Voice); Add(note, duration); placed = true; }
                NoteSequencer.PadTo(scratch, start, note.Voice);
                Add(member.Copy(keepId: true), member.Duration.Plain());
            }
            start = next;
        }
        if (!placed) { NoteSequencer.PadTo(scratch, at, note.Voice); Add(note, duration); }
        // One rest for each note still to come, rather than a few long ones.
        var unit = new Duration(duration.Value);
        while (old.Count == 0 && scratch.UsedTicks % unit.Ticks == 0 && scratch.UsedTicks + unit.Ticks <= length)
            scratch.AddNote(new Note { Voice = note.Voice, Duration = unit });
        NoteSequencer.PadTo(scratch, length, note.Voice);

        foreach (var n in scratch.Notes)
        {
            n.Duration = n.Duration with { Tuplet = ratio };
            n.TupletGroup = group;
        }
        return scratch.Notes;
    }

    /// <summary>Puts new notes in the place of a run of old ones.</summary>
    private void Exchange(Guid staffId, Measure measure, List<Note> before, List<Note> after, string description)
    {
        var notes = measure.Notes.ToList();
        int index = notes.IndexOf(before[0]);
        notes.RemoveRange(index, before.Count);
        notes.InsertRange(index, after);
        ReplaceContents(staffId, measure.Number, description, notes);
    }

    private void ReplaceContents(Guid staffId, int measureNumber, string description, List<Note> notes) =>
        Execute(new RewriteMeasuresCommand(staffId, description, new Dictionary<int, List<Note>> { [measureNumber] = notes }));
}
