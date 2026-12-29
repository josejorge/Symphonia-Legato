// File: PassageWriter.cs
// Description: Works out what a staff's measures hold after music is written over them, keeping everything else on its beat.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.NotationEngine;

/// <summary>
/// Writes a run of notes over a staff from a given beat. Notes outside the written stretch
/// keep their beat: whatever it covers is replaced, and a note it only half covers leaves a
/// rest behind. Notes crossing a bar line are split and tied. A tuplet cannot be split: one that
/// is partly covered goes altogether, and one that would cross a bar line stops the writing
/// (<see cref="SplitsTuplet"/>). Nothing in the score changes
/// here; the result is handed to <see cref="RewriteMeasuresCommand"/>.
/// </summary>
internal sealed class PassageWriter
{
    /// <summary>New contents by measure number. Numbers past the end need new measures.</summary>
    public Dictionary<int, List<Note>> Contents { get; } = [];

    /// <summary>Every written note and rest, in order, including tied continuations.</summary>
    public List<Guid> Written { get; } = [];

    /// <summary>Measure in which each given note begins.</summary>
    public Dictionary<Guid, int> MeasureOf { get; } = [];

    /// <summary>Sounding notes that were there before and are gone now.</summary>
    public int Replaced { get; private set; }

    /// <summary>The notes cannot be written here without cutting a tuplet in two.</summary>
    public bool SplitsTuplet { get; private set; }

    private readonly Staff _staff;
    private Measure _target = null!; // scratch copy of the measure being written
    private int _number;

    public PassageWriter(Staff staff, int measureNumber, int tick, IReadOnlyList<Note> notes)
    {
        _staff = staff;
        SplitsTuplet = staff.GetMeasure(measureNumber) is { } first && StartsInsideTuplet(first, tick);
        if (SplitsTuplet) return;
        Begin(measureNumber, tick);
        for (int i = 0; i < notes.Count && !SplitsTuplet; i++)
        {
            if (notes[i].TupletGroup is not { } group) { Write(notes[i]); continue; }
            var tuplet = notes.Skip(i).TakeWhile(n => n.TupletGroup == group).ToList();
            WriteTuplet(tuplet);
            i += tuplet.Count - 1;
        }
        if (!SplitsTuplet) Finish();
    }

    private static bool StartsInsideTuplet(Measure measure, int tick) =>
        measure.Notes.Any(n => n.TupletGroup is not null && n.TickOffset < tick)
        && measure.Notes.Find(n => n.TickOffset >= tick)?.TupletGroup is { } group
        && measure.TupletOf(group)[0].TickOffset < tick;

    private void WriteTuplet(List<Note> tuplet)
    {
        if (_target.IsFull)
        {
            Finish();
            Begin(_number + 1, 0);
        }
        foreach (var note in tuplet)
        {
            _target.AddNote(note);
            MeasureOf[note.Id] = _number;
            Written.Add(note.Id);
        }
        SplitsTuplet = _target.RemainingTicks < 0;
    }

    private void Begin(int number, int tick)
    {
        _number = number;
        var source = _staff.GetMeasure(number);
        // Past the end of the score the last meter carries on.
        _target = new Measure { TimeSignature = (source ?? _staff.Measures.MaxBy(m => m.Number))?.TimeSignature ?? TimeSignature.Common };
        foreach (var note in source?.Notes ?? [])
            if (note.TickOffset + note.Duration.Ticks <= tick) _target.AddNote(note);
        NoteSequencer.PadTo(_target, tick);
    }

    private void Write(Note note)
    {
        int left = note.Duration.Ticks;
        bool tiedOnwards = note.IsTiedTo;
        var piece = note;
        while (left > 0)
        {
            int capacity = _target.TimeSignature.TicksPerMeasure;
            if (_target.UsedTicks >= capacity)
            {
                Finish();
                Begin(_number + 1, 0);
                continue;
            }
            MeasureOf.TryAdd(note.Id, _number);
            int start = _target.UsedTicks, before = _target.Notes.Count;
            int length = Math.Min(left, capacity - start);
            left -= length;
            piece.IsTiedTo = left > 0 ? !note.IsRest : tiedOnwards;
            NoteSequencer.Place(_target, piece, start, start + length);
            Written.AddRange(_target.Notes.Skip(before).Select(n => n.Id));
            piece = NoteSequencer.Continuation(note);
        }
    }

    /// <summary>Adds back what follows the written stretch in this measure, on its old beat.</summary>
    private void Finish()
    {
        var old = _staff.GetMeasure(_number)?.Notes ?? [];
        int end = _target.UsedTicks;
        var broken = old.Where(n => n.TickOffset < end).Select(n => n.TupletGroup).OfType<Guid>().ToHashSet();
        foreach (var note in old.Where(n => n.TickOffset >= end && !(n.TupletGroup is { } g && broken.Contains(g))).ToList())
        {
            NoteSequencer.PadTo(_target, note.TickOffset);
            _target.AddNote(note);
        }
        var kept = _target.Notes.Select(n => n.Id).ToHashSet();
        Replaced += old.Count(n => !n.IsRest && !kept.Contains(n.Id));
        Contents[_number] = _target.Notes;
    }
}
