// File: Passage.cs
// Description: A stretch of copied music (notes, rests and the slurs inside it), independent of the score it came from.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.NotationEngine;

/// <summary>
/// What Copy puts on the clipboard. Notes follow each other without gaps: beats that were
/// left blank between two copied notes become rests, so the rhythm survives pasting. A tuplet
/// is always copied whole, with rests for the notes that were not selected.
/// </summary>
public sealed class Passage
{
    private readonly List<Note> _notes = [];
    private readonly List<(int From, int To, CurveDirection Direction)> _slurs = [];

    private Passage() { }

    /// <summary>How many sounding notes (not rests) the passage holds.</summary>
    public int NoteCount => _notes.Count(n => !n.IsRest);

    /// <summary>Copies the given notes of a staff, or returns null if none of them exist.</summary>
    public static Passage? Copy(Staff staff, IReadOnlySet<Guid> noteIds)
    {
        var passage = new Passage();
        var indexOf = new Dictionary<Guid, int>(); // original note → place in the passage
        int measureStart = 0, end = 0;
        foreach (var measure in staff.Measures.OrderBy(m => m.Number))
        {
            var tuplets = measure.Notes.Where(n => noteIds.Contains(n.Id)).Select(n => n.TupletGroup).OfType<Guid>().ToHashSet();
            foreach (var note in measure.Notes.Where(n => noteIds.Contains(n.Id) || (n.TupletGroup is { } g && tuplets.Contains(g))))
            {
                int start = measureStart + note.TickOffset;
                if (passage._notes.Count > 0)
                    passage._notes.AddRange(NoteSequencer.Decompose(start - end).Select(d => new Note { Duration = d }));
                bool chosen = noteIds.Contains(note.Id);
                if (chosen) indexOf[note.Id] = passage._notes.Count;
                passage._notes.Add(chosen ? note.Copy() : note.ToRest().Copy());
                end = measureStart + measure.EndOf(note);
            }
            measureStart += measure.TimeSignature.TicksPerMeasure;
        }
        if (passage._notes.Count == 0) return null;

        passage._notes[^1].IsTiedTo = false; // the note it was tied to stayed behind
        foreach (var slur in staff.Measures.SelectMany(m => m.Slurs))
            if (indexOf.TryGetValue(slur.StartNoteId, out int from) && indexOf.TryGetValue(slur.EndNoteId, out int to))
                passage._slurs.Add((from, to, slur.Direction));
        return passage;
    }

    /// <summary>Fresh notes and slurs to place in a score; every call gives new identities,
    /// so the same passage can be pasted any number of times.</summary>
    internal (List<Note> Notes, List<Slur> Slurs) Instantiate()
    {
        var notes = _notes.Select(n => n.Copy()).ToList();
        foreach (var tuplet in notes.Where(n => n.TupletGroup is not null).GroupBy(n => n.TupletGroup).ToList())
        {
            var group = Guid.NewGuid();
            foreach (var note in tuplet) note.TupletGroup = group;
        }
        var slurs = _slurs.Select(s => new Slur
        {
            StartNoteId = notes[s.From].Id, EndNoteId = notes[s.To].Id, Direction = s.Direction
        }).ToList();
        return (notes, slurs);
    }
}
