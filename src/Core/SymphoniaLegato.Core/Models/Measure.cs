// File: Measure.cs
// Description: A measure within a staff — notes, dynamics, hairpins, barline type, and the AddNote logic note entry flows through.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.3.0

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

    /// <summary>Total ticks currently occupied by notes/rests.</summary>
    public int UsedTicks => Notes.Sum(n => n.Duration.Ticks);

    /// <summary>Ticks remaining before measure is full.</summary>
    public int RemainingTicks => TimeSignature.TicksPerMeasure - UsedTicks;

    public bool IsFull => RemainingTicks <= 0;

    public void AddNote(Note note)
    {
        note.TickOffset = UsedTicks;
        Notes.Add(note);
    }

    /// <summary>Inserts a note at an index and moves the later ones along.</summary>
    public void InsertNote(int index, Note note)
    {
        Notes.Insert(Math.Clamp(index, 0, Notes.Count), note);
        RecalculateOffsets();
    }

    /// <summary>Re-derives every tick offset from the note order, so notes always sit
    /// back to back. Must run after any insertion, removal or duration change —
    /// otherwise two notes can end up on the same tick.</summary>
    public void RecalculateOffsets()
    {
        int tick = 0;
        foreach (var n in Notes)
        {
            n.TickOffset = tick;
            tick += n.Duration.Ticks;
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
