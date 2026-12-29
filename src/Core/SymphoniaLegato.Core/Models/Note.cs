// File: Note.cs
// Description: A single pitched note (or rest) with articulation, hand assignment, chord notes, and all playback/notation metadata.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.4.0

namespace SymphoniaLegato.Core.Models;

/// <summary>Articulation marking on a note.</summary>
public enum Articulation
{
    None, Staccato, Staccatissimo, Accent, Tenuto,
    Marcato, Fermata, Trill, Mordent, Turn, Snap
}

/// <summary>Which hand plays this note (for piano coloring).</summary>
public enum Hand { Unassigned, Right, Left }

/// <summary>
/// A single pitched note (or rest) within a measure, carrying all its musical properties.
/// </summary>
public sealed class Note
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Null = rest.</summary>
    public Pitch? Pitch { get; set; }

    private int _voice = 1;
    /// <summary>1 or 2. Two voices on a staff are independent: each has its own rhythm, e.g. a
    /// melody (1, stems up) over held notes (2, stems down).</summary>
    public int Voice { get => _voice; set => _voice = Math.Clamp(value, 1, Measure.MaxVoices); }

    public Duration Duration { get; set; }
    public int TickOffset { get; set; }

    /// <summary>Notes and rests of one tuplet share this value and follow each other in one
    /// measure. A tuplet is always complete: what is not played is a rest.</summary>
    public Guid? TupletGroup { get; set; }

    public bool IsRest => Pitch is null;
    /// <summary>Derived: the previous note is tied into this one (set by ScorePostProcessor).</summary>
    public bool IsTiedFrom { get; set; }
    /// <summary>This note is tied to the next one. Ignored while the next note has a
    /// different pitch, so deleting and undoing never corrupts a tie.</summary>
    public bool IsTiedTo { get; set; }
    public bool IsSlurStart { get; set; }
    public bool IsSlurEnd { get; set; }

    public Articulation Articulation { get; set; } = Articulation.None;
    public Hand Hand { get; set; } = Hand.Unassigned;

    /// <summary>Semitone offset for playback (e.g. vibrato, bend).</summary>
    public float PitchBend { get; set; }

    /// <summary>Velocity 0–127.</summary>
    public int Velocity { get; set; } = 80;

    /// <summary>Additional notes forming a chord with this note.</summary>
    public List<Pitch> ChordNotes { get; init; } = [];

    /// <summary>Fingering suggestion (1–5, 0 = none).</summary>
    public int Fingering { get; set; }

    /// <summary>Staff-line/space position from the bottom line of the staff (1 = bottom line).</summary>
    public int StaffPosition { get; set; }

    // ── Beam group ──────────────────────────────────────────────────
    /// <summary>0 = not in a beam group; same non-zero value = beamed together.</summary>
    public int BeamGroup { get; set; }
    public bool IsBeamStart { get; set; }
    public bool IsBeamEnd { get; set; }

    // ── Stem ────────────────────────────────────────────────────────
    public StemDirection Stem { get; set; } = StemDirection.Auto;

    // ── Accidentals ─────────────────────────────────────────────────
    /// <summary>True when this note needs an explicit accidental drawn.</summary>
    public bool ShowAccidental { get; set; }

    /// <summary>Same as <see cref="ShowAccidental"/>, one entry per <see cref="ChordNotes"/> pitch.</summary>
    public List<bool> ChordShowAccidentals { get; init; } = [];

    // ── Lyrics ──────────────────────────────────────────────────────
    public List<Lyric> Lyrics { get; init; } = [];

    /// <summary>A separate note with the same music. State the score works out for itself
    /// (beams, stems, positions) is left to be derived again.</summary>
    /// <param name="keepId">True to stand in for this note, so slurs and the selection still
    /// find it; false for an independent copy.</param>
    public Note Copy(bool keepId = false)
    {
        var copy = new Note
        {
            Id = keepId ? Id : Guid.NewGuid(),
            Voice = Voice, Pitch = Pitch, Duration = Duration, TickOffset = TickOffset, TupletGroup = TupletGroup, IsTiedTo = IsTiedTo,
            Articulation = Articulation, Hand = Hand, PitchBend = PitchBend, Velocity = Velocity, Fingering = Fingering
        };
        copy.ChordNotes.AddRange(ChordNotes);
        copy.Lyrics.AddRange(Lyrics.Select(l => new Lyric
        {
            NoteId = copy.Id, Text = l.Text, Verse = l.Verse, Syllable = l.Syllable
        }));
        return copy;
    }

    /// <summary>A rest standing exactly where this note is.</summary>
    public Note ToRest() => new() { Id = Id, Voice = Voice, Duration = Duration, TickOffset = TickOffset, TupletGroup = TupletGroup, Hand = Hand };

    public override string ToString() =>
        IsRest ? $"Rest({Duration})" : $"{Pitch}({Duration})";
}
