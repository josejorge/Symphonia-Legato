// File: Duration.cs
// Description: Note duration (value + dot count) with tick-length computation; 1 quarter note = 1024 ticks.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.1.0

namespace SymphoniaLegato.Core.Models;

/// <summary>Standard note value types.</summary>
public enum NoteValue
{
    Maxima        = 32768,
    Long          = 16384,
    Breve         = 8192,
    Whole         = 4096,
    Half          = 2048,
    Quarter       = 1024,
    Eighth        = 512,
    Sixteenth     = 256,
    ThirtySecond  = 128,
    SixtyFourth   = 64,
    OneTwentyEighth = 32
}

/// <summary>
/// How a tuplet squeezes or stretches its notes: <c>Actual</c> notes in the time of
/// <c>Normal</c>; a triplet is 3 in the time of 2. The default value means "no tuplet".
/// </summary>
public readonly record struct TupletRatio(int Actual, int Normal)
{
    public static readonly TupletRatio Triplet = new(3, 2);

    public bool IsTuplet => Actual > 0 && Normal > 0;

    /// <summary>The usual ratio for a number of notes. Two and four notes stretch to fill
    /// the three of a compound beat; the others are squeezed.</summary>
    public static TupletRatio For(int notes) => notes switch
    {
        2 => new(2, 3), 3 => Triplet, 4 => new(4, 3), 5 => new(5, 4), 6 => new(6, 4), 7 => new(7, 4), 9 => new(9, 8),
        _ => throw new ArgumentOutOfRangeException(nameof(notes), notes, "No usual ratio for this tuplet")
    };

    public override string ToString() => $"{Actual}:{Normal}";
}

/// <summary>
/// Immutable duration expressed as a base <see cref="NoteValue"/> plus optional dots.
/// The unit of measure is the "division tick" — one quarter note = 1024 ticks.
/// </summary>
public readonly record struct Duration(NoteValue Value, int Dots = 0, TupletRatio Tuplet = default)
{
    public static readonly Duration Whole        = new(NoteValue.Whole);
    public static readonly Duration Half         = new(NoteValue.Half);
    public static readonly Duration Quarter      = new(NoteValue.Quarter);
    public static readonly Duration Eighth       = new(NoteValue.Eighth);
    public static readonly Duration Sixteenth    = new(NoteValue.Sixteenth);
    public static readonly Duration ThirtySecond = new(NoteValue.ThirtySecond);
    public static readonly Duration DottedHalf   = new(NoteValue.Half, 1);
    public static readonly Duration DottedQuarter = new(NoteValue.Quarter, 1);
    public static readonly Duration DottedEighth  = new(NoteValue.Eighth, 1);

    /// <summary>Parts per tick in <see cref="Exact"/>: divisible by 9, 5, 7, 11 and 13, so the
    /// notes of every usual tuplet add up without rounding errors.</summary>
    public const long Resolution = 45045;

    /// <summary>Length in 1/<see cref="Resolution"/> ticks. Add these up, never <see cref="Ticks"/>,
    /// when notes may belong to a tuplet.</summary>
    public long Exact => Tuplet.IsTuplet ? WrittenTicks * Resolution * Tuplet.Normal / Tuplet.Actual : WrittenTicks * Resolution;

    /// <summary>Length in ticks (1 quarter = 1024). Rounded down inside a tuplet, so a note
    /// never reaches into the next one.</summary>
    public int Ticks => (int)(Exact / Resolution);

    /// <summary>The same note value outside its tuplet.</summary>
    public Duration Plain() => this with { Tuplet = default };

    /// <summary>Length the note would have outside its tuplet.</summary>
    public int WrittenTicks
    {
        get
        {
            int base_ = (int)Value;
            int total = base_;
            for (int i = 0; i < Dots; i++)
            {
                base_ /= 2;
                total += base_;
            }
            return total;
        }
    }

    public override string ToString() => $"{Value}{new string('.', Dots)}{(Tuplet.IsTuplet ? $"[{Tuplet}]" : "")}";
}
