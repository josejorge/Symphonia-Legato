// File: Measure.cs
// Description: A measure within a staff — notes, dynamics, hairpins, barline type, and the AddNote logic note entry flows through.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.5.0

namespace SymphoniaLegato.Core.Models;

/// <summary>Barline style.</summary>
public enum BarlineType
{
    Single, Double, Final, RepeatStart, RepeatEnd, Dashed, Dotted, None
}

/// <summary>
/// One measure of music on a single staff. Carries notes, clef changes,
/// time/key changes, dynamics, and barline information.
/// </summary>
public sealed class Measure
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public int Number { get; set; }

    public TimeSignature TimeSignature { get; set; } = TimeSignature.Common;
    public KeySignature? KeySignatureChange { get; set; }
    public Clef? ClefChange { get; set; }

    public const int MaxVoices = 2;

    /// <summary>The notes and rests of all voices: first those of voice 1 in order, then those
    /// of voice 2. Within a voice they follow each other without gaps.</summary>
    public List<Note> Notes { get; init; } = [];
    public List<Dynamic> Dynamics { get; init; } = [];
    public List<Hairpin> Hairpins { get; init; } = [];
    public List<TempoMarking> TempoMarkings { get; init; } = [];
    public List<Slur> Slurs { get; init; } = [];
    public List<TextAnnotation> Annotations { get; init; } = [];

    public BarlineType StartBarline { get; set; } = BarlineType.Single;
    public BarlineType EndBarline { get; set; } = BarlineType.Single;

    public bool IsPickup { get; set; }

    /// <summary>The user asked for a new line (system) of music to begin here. Every staff
    /// carries the same value; lines also still wrap on their own when they are full.</summary>
    public bool StartsNewLine { get; set; }
    /// <summary>How many times a section closed by a repeat sign here is played; below 2
    /// means the usual twice.</summary>
    public int RepeatCount { get; set; } = 1;

    /// <summary>For a first, second… ending: the times through on which this measure is
    /// played. Empty = always. Neighbouring measures with the same numbers share a bracket.</summary>
    public IReadOnlyList<int> Endings { get; set; } = [];

    /// <summary>The notes and rests of one voice, in order.</summary>
    public List<Note> In(int voice) => Notes.Where(n => n.Voice == voice).ToList();

    /// <summary>Voice 2 is used here, so voice 1 goes up and voice 2 down.</summary>
    public bool HasTwoVoices => Notes.Any(n => n.Voice == MaxVoices);

    /// <summary>Ticks currently occupied by the notes and rests of a voice.</summary>
    public int UsedIn(int voice) => Rounded(Notes.Where(n => n.Voice == voice).Sum(n => n.Duration.Exact));

    /// <summary>Ticks occupied by the longest voice.</summary>
    public int UsedTicks => Enumerable.Range(1, MaxVoices).Max(UsedIn);

    // Rounded once, after adding up: three triplet notes fill their beat exactly.
    private static int Rounded(long exact) => (int)((exact + Duration.Resolution / 2) / Duration.Resolution);

    /// <summary>Where a note ends, which is where the next one begins.</summary>
    public int EndOf(Note note) =>
        Notes.IndexOf(note) is >= 0 and var i && i + 1 < Notes.Count && Notes[i + 1].Voice == note.Voice
            ? Notes[i + 1].TickOffset : UsedIn(note.Voice);

    /// <summary>All notes and rests of a tuplet, in order.</summary>
    public List<Note> TupletOf(Guid group) => Notes.Where(n => n.TupletGroup == group).ToList();

    /// <summary>Ticks remaining before a voice fills the measure.</summary>
    public int RemainingIn(int voice) => TimeSignature.TicksPerMeasure - UsedIn(voice);

    /// <summary>Adds a note after the others of its voice.</summary>
    public void AddNote(Note note)
    {
        note.TickOffset = UsedIn(note.Voice);
        Notes.Insert(PlaceOf(note.Voice, int.MaxValue), note);
    }

    /// <summary>Where the n-th note of a voice is, or would go, in <see cref="Notes"/>.</summary>
    public int PlaceOf(int voice, int index) =>
        Notes.Count(n => n.Voice < voice) + Math.Clamp(index, 0, Notes.Count(n => n.Voice == voice));

    /// <summary>Inserts a note at an index within its voice and moves the later ones along.</summary>
    public void InsertNote(int index, Note note)
    {
        Notes.Insert(PlaceOf(note.Voice, index), note);
        RecalculateOffsets();
    }

    /// <summary>Re-derives every tick offset from the note order, so notes always sit
    /// back to back. Must run after any insertion, removal or duration change —
    /// otherwise two notes can end up on the same tick.</summary>
    public void RecalculateOffsets()
    {
        if (Notes.Zip(Notes.Skip(1)).Any(pair => pair.Second.Voice < pair.First.Voice))
        {
            var sorted = Notes.OrderBy(n => n.Voice).ToList(); // keeps the order within a voice
            Notes.Clear();
            Notes.AddRange(sorted);
        }
        var exact = new long[MaxVoices + 1];
        foreach (var n in Notes)
        {
            n.TickOffset = Rounded(exact[n.Voice]);
            exact[n.Voice] += n.Duration.Exact;
        }
    }
}

/// <summary>Free-text annotation placed at a score position.</summary>
public sealed class TextAnnotation
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Text { get; set; } = string.Empty;
    public int TickOffset { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public bool IsBold { get; set; }
    public bool IsItalic { get; set; }
    public double FontSize { get; set; } = 10;
}
