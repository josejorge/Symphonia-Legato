// File: ILayoutEngine.cs
// Description: Layout computation contract and the full LayoutResult tree of types that ScoreCanvas renders directly.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.4.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Core.Interfaces;

/// <summary>Result of a layout computation — a list of ready-to-render pages.</summary>
public sealed class LayoutResult
{
    public IReadOnlyList<RenderedPage> Pages { get; init; } = [];
    public TimeSpan ComputationTime { get; init; }
}

/// <summary>One rendered page, containing system layout information.</summary>
public sealed class RenderedPage
{
    public int PageNumber { get; init; }
    public double WidthPx { get; init; }
    public double HeightPx { get; init; }
    /// <summary>Title block; empty on every page but the first.</summary>
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string Composer { get; init; } = string.Empty;
    /// <summary>Top of the title block, and pixels per staff space (for its font sizes).</summary>
    public double TitleY { get; init; }
    public double StaffSpace { get; init; }
    public IReadOnlyList<RenderedSystem> Systems { get; init; } = [];
}

/// <summary>A system (horizontal row of staves) within a page.</summary>
public sealed class RenderedSystem
{
    public double X { get; init; }
    public double Y { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    public int FirstMeasure { get; init; }
    public int LastMeasure { get; init; }
    public IReadOnlyList<RenderedStaff> Staves { get; init; } = [];
}

/// <summary>A single staff line within a system, with per-measure element positions.</summary>
public sealed class RenderedStaff
{
    public Guid StaffId { get; init; }
    public double Y { get; init; }
    public double Height { get; init; }
    /// <summary>The next staff belongs to the same instrument (piano: both hands), so bar
    /// lines run through and a brace joins them.</summary>
    public bool JoinsNext { get; init; }
    public IReadOnlyList<RenderedMeasure> Measures { get; init; } = [];
}

/// <summary>A measure with absolute pixel coordinates for all its elements.</summary>
public sealed class RenderedMeasure
{
    public int MeasureNumber { get; init; }
    public double X { get; init; }
    public double Width { get; init; }
    /// <summary>Left edge of the note area (right of the clef/key/time header).</summary>
    public double NotesStartX { get; init; }
    /// <summary>Right edge of the note area (just inside the closing bar line).</summary>
    public double NotesEndX { get; init; }
    /// <summary>Left edge of each header symbol (meaningful when the matching Show… is true).</summary>
    public double ClefX { get; init; }
    public double KeySignatureX { get; init; }
    public double TimeSignatureX { get; init; }
    /// <summary>When a key change removes all accidentals: the old key, drawn as naturals.</summary>
    public int CancelledFifths { get; init; }
    /// <summary>Tick → X for every note column, ascending, ending at the bar line. Spacing
    /// is not linear in time, so the playback cursor must go through this map.</summary>
    public IReadOnlyList<(int Tick, double X)> Columns { get; init; } = [];

    /// <summary>X of a tick inside this measure, interpolated between note columns.</summary>
    public double XAtTick(double tick)
    {
        for (int i = 1; i < Columns.Count; i++)
        {
            var (t0, x0) = Columns[i - 1];
            var (t1, x1) = Columns[i];
            if (tick <= t1) return x0 + (x1 - x0) * Math.Clamp((tick - t0) / Math.Max(1, t1 - t0), 0, 1);
        }
        return NotesEndX;
    }

    public BarlineType StartBarline { get; init; }
    /// <summary>Where the start bar line goes: after the clef, key and time, if shown.</summary>
    public double StartBarlineX { get; init; }
    /// <summary>First/second-ending bracket over this measure (top staff only).</summary>
    public RenderedEnding? Ending { get; init; }
    public BarlineType EndBarline { get; init; }
    public bool ShowClef { get; init; }
    public bool ShowTimeSignature { get; init; }
    public bool ShowKeySignature { get; init; }
    public TimeSignature TimeSignature { get; init; }
    public KeySignature KeySignature { get; init; }
    public ClefType ClefType { get; init; }
    public IReadOnlyList<RenderedNoteElement> Elements { get; init; } = [];
    public IReadOnlyList<RenderedHairpin> Hairpins { get; init; } = [];
    public IReadOnlyList<RenderedSlur> Slurs { get; init; } = [];
    public IReadOnlyList<RenderedDynamic> Dynamics { get; init; } = [];
    public IReadOnlyList<RenderedTempo> TempoMarkings { get; init; } = [];
    public IReadOnlyList<RenderedBeam> Beams { get; init; } = [];
    public IReadOnlyList<RenderedTuplet> Tuplets { get; init; } = [];
}

/// <summary>The number of a triplet or other tuplet. Notes that are not under one beam also get
/// a bracket, from StartX to EndX. Y is the bracket's line and the number's centre.</summary>
public sealed record RenderedTuplet(int Number, double StartX, double EndX, double Y, bool Above, bool HasBracket);

/// <summary>One measure's piece of an ending bracket. An open bracket has no hook at its end.</summary>
public sealed record RenderedEnding(string Text, bool IsFirst, bool IsLast, bool IsClosed);

/// <summary>A rendered hairpin (crescendo/decrescendo) with pixel coordinates.</summary>
public sealed class RenderedHairpin
{
    public double StartX { get; init; }
    public double EndX { get; init; }
    public double Y { get; init; }
    public HairpinType Type { get; init; }
}

/// <summary>A rendered slur with Bézier control points.</summary>
public sealed class RenderedSlur
{
    public double StartX { get; init; }
    public double StartY { get; init; }
    public double EndX { get; init; }
    public double EndY { get; init; }
    public double Cp1X { get; init; }
    public double Cp1Y { get; init; }
    public double Cp2X { get; init; }
    public double Cp2Y { get; init; }
    public bool CurvesUp { get; init; }
    public bool IsTie { get; init; }
}

/// <summary>A rendered dynamic marking.</summary>
public sealed class RenderedDynamic
{
    public string Symbol { get; init; } = string.Empty;
    public double X { get; init; }
    public double Y { get; init; }
}

/// <summary>A rendered tempo marking.</summary>
public sealed class RenderedTempo
{
    public string Text { get; init; } = string.Empty;
    public int? BPM { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
}

/// <summary>A rendered beam (filled rectangle connecting two note stems).</summary>
public sealed class RenderedBeam
{
    public double StartX { get; init; }
    public double StartY { get; init; }
    public double EndX { get; init; }
    public double EndY { get; init; }
    public int BeamLevel { get; init; }  // 0 = primary beam, 1 = secondary (16th), etc.
    public double Thickness { get; init; } // coordinates are the beam's centre line
}

/// <summary>A note/rest/chord element with its absolute render position and all notation metadata.</summary>
public sealed class RenderedNoteElement
{
    public Guid NoteId { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public int StaffPosition { get; init; }
    /// <summary>Tick offset of this note within its measure (for the playback cursor).</summary>
    public int TickOffset { get; init; }
    /// <summary>Duration of this note in ticks (for the playback cursor).</summary>
    public int DurationTicks { get; init; }
    public bool IsRest { get; init; }
    /// <summary>Part of a tuplet: a rest here is a place for a note.</summary>
    public bool InTuplet { get; init; }
    public int Voice { get; init; } = 1;
    /// <summary>The measure has two voices, so everything belonging to voice 1 goes above and
    /// everything belonging to voice 2 below.</summary>
    public bool SharesStaff { get; init; }
    /// <summary>Pixels its accidentals (to the left) and dots (to the right) must keep clear
    /// for the other voice.</summary>
    public double AccidentalShift { get; init; }
    public double DotShift { get; init; }

    // Ledger lines
    public bool NeedsLedgerLines { get; init; }
    public int LedgerLineCount { get; init; }
    public bool LedgerLinesAbove { get; init; }

    // Notehead / duration
    public NoteValue NoteValue { get; init; }
    public int Dots { get; init; }

    // Stem
    public StemDirection Stem { get; init; }
    /// <summary>X of the stem, and Y of the notehead it starts from (the far one in a chord).</summary>
    public double StemX { get; init; }
    public double StemStartY { get; init; }
    public double StemEndY { get; set; }  // absolute Y of stem tip; beaming adjusts it

    // Beam
    public int BeamGroup { get; init; }
    public bool IsBeamStart { get; init; }
    public bool IsBeamEnd { get; init; }

    // Accidental
    public bool ShowAccidental { get; init; }
    public Accidental Accidental { get; init; }

    // Articulation
    public Articulation Articulation { get; init; }

    // Hand coloring
    public Hand Hand { get; init; }

    // Chord notes (additional pitches, with their staff positions)
    public IReadOnlyList<(int StaffPosition, bool ShowAccidental, Accidental Accidental)> ChordPositions { get; init; } = [];
    /// <summary>X of each chord notehead — adjacent steps are drawn side by side.</summary>
    public IReadOnlyList<double> ChordX { get; init; } = [];

    /// <summary>Staff positions of the ledger lines a notehead needs.</summary>
    public static IEnumerable<int> LedgerPositions(int staffPosition)
    {
        for (int p = 11; p <= staffPosition; p += 2) yield return p;   // above the staff
        for (int p = -1; p >= staffPosition; p -= 2) yield return p;   // below the staff
    }

    // Lyrics (verse → text)
    public IReadOnlyList<(int Verse, string Text, LyricSyllable Syllable)> Lyrics { get; init; } = [];
}

/// <summary>Layout computation contract.</summary>
public interface ILayoutEngine
{
    LayoutResult ComputeLayout(Score score, LayoutOptions options);
    LayoutResult ComputePageLayout(Score score, LayoutOptions options, int pageNumber);
}

public sealed class LayoutOptions
{
    public double Zoom { get; set; } = 1.0;          // 0.25–8.0
    public double DPI { get; set; } = 96;
    public double StaffSpacingPx { get; set; } = 24; // space between staff lines
    public double SystemSpacingPx { get; set; } = 64;
    public double PageMarginPx { get; set; } = 60;
    public int MeasuresPerSystemHint { get; set; } = 0;  // 0 = auto
    public bool ForPrinting { get; set; }
}
