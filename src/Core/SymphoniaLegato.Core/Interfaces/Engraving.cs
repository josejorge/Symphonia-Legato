// File: Engraving.cs
// Description: Decides which music symbols and straight lines make up a measure and exactly where they go. Shared by the screen and SVG drawing.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.2.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Core.Interfaces;

/// <summary>What a placed symbol is, so a renderer can colour selected notes.</summary>
public enum SymbolRole { Mark, Notehead, Rest }

/// <summary>A font symbol at a position in pixels. <c>Scale</c> is relative to normal size.</summary>
public readonly record struct PlacedSymbol(MusicSymbol Symbol, double X, double Y,
    SymbolRole Role = SymbolRole.Mark, Guid? NoteId = null, double Scale = 1);

/// <summary>A straight line in pixels.</summary>
public readonly record struct Stroke(double X1, double Y1, double X2, double Y2, double Width);

/// <summary>
/// The engraving rules. Every renderer draws exactly what this returns, so the screen, PNG,
/// PDF and SVG cannot drift apart. "sp" is one staff space in pixels; "top" is the Y of the
/// staff's top line. Constants are in staff spaces.
/// </summary>
public static class Engraving
{
    private const double StemWidth = 0.12, LedgerWidth = 0.16, LedgerReach = 0.4, StaffLineWidth = 0.11;
    private const double ThinBar = 0.18, BarGap = 0.37;
    public const double ThickBar = 0.55;
    private const double BracketWidth = 0.14, BraceGap = 0.25;
    /// <summary>Height above the staff of an ending's bracket, and the length of its hooks.</summary>
    public const double EndingHeight = 4.4, EndingHook = 1.3;
    /// <summary>Length of a tuplet bracket's hooks, and the free space on each side of its number.</summary>
    private const double TupletHook = 0.7, TupletNumberGap = 0.35;
    /// <summary>Room the repeat sign needs beside the notes.</summary>
    public const double RepeatSignWidth = ThickBar + BarGap + ThinBar + BarGap + 0.42;

    // Staff positions of F C G D A E B sharps and B E A D G C F flats in treble clef.
    private static readonly int[] SharpPositions = [9, 6, 10, 7, 4, 8, 5];
    private static readonly int[] FlatPositions  = [5, 8, 4, 7, 3, 6, 2];

    private static double YOf(double top, double sp, int position) => top + (9 - position) * sp / 2;

    // ── Lines ─────────────────────────────────────────────────────────

    public static double StaffLine(double sp) => StaffLineWidth * sp;

    /// <summary>Bar lines, endings, stems and ledger lines of a measure. Bar lines end at
    /// "barBottom": this staff's bottom line, or the next staff's top line when both belong
    /// to one instrument.</summary>
    public static IEnumerable<Stroke> Strokes(RenderedMeasure m, double top, double sp, double barBottom)
    {
        // A measure's plain left edge is the previous measure's right bar line.
        if (m.StartBarline != BarlineType.Single)
            foreach (var s in Bar(m.StartBarline, m.StartBarlineX, isStart: true, top, barBottom, sp)) yield return s;
        foreach (var s in Bar(m.EndBarline, m.X + m.Width, isStart: false, top, barBottom, sp)) yield return s;

        if (m.Ending is { } ending)
        {
            double y = top - EndingHeight * sp, hook = y + EndingHook * sp, width = BracketWidth * sp;
            double right = m.X + m.Width - (ending.IsLast ? BarGap * sp : 0);
            yield return new Stroke(m.X, y, right, y, width);
            if (ending.IsFirst) yield return new Stroke(m.X, y, m.X, hook, width);
            if (ending is { IsLast: true, IsClosed: true }) yield return new Stroke(right, y, right, hook, width);
        }

        foreach (var t in m.Tuplets.Where(t => t.HasBracket))
        {
            double width = BracketWidth * sp, hook = t.Y + (t.Above ? 1 : -1) * TupletHook * sp;
            double middle = (t.StartX + t.EndX) / 2, gap = (TupletNumberWidth(t.Number) / 2 + TupletNumberGap) * sp;
            yield return new Stroke(t.StartX, hook, t.StartX, t.Y, width);
            yield return new Stroke(t.StartX, t.Y, middle - gap, t.Y, width);
            yield return new Stroke(middle + gap, t.Y, t.EndX, t.Y, width);
            yield return new Stroke(t.EndX, t.Y, t.EndX, hook, width);
        }

        // Half and whole rests need a line to sit on or hang from, also outside the staff.
        foreach (var el in m.Elements.Where(e => e is { IsRest: true, NoteValue: NoteValue.Half or NoteValue.Whole }
                                                 && e.StaffPosition is < 1 or > 9))
        {
            double y = YOf(top, sp, el.StaffPosition), half = Width(el.NoteValue) / 2 + LedgerReach;
            yield return new Stroke(el.X - half * sp, y, el.X + half * sp, y, LedgerWidth * sp);
        }

        foreach (var el in m.Elements.Where(e => !e.IsRest))
        {
            foreach (var (x, position) in Heads(el))
                foreach (int p in RenderedNoteElement.LedgerPositions(position))
                {
                    double y = YOf(top, sp, p), half = Width(el.NoteValue) / 2 + LedgerReach;
                    yield return new Stroke(x - half * sp, y, x + half * sp, y, LedgerWidth * sp);
                }
            if (el.Stem is StemDirection.Up or StemDirection.Down)
                yield return new Stroke(el.StemX, el.StemStartY, el.StemX, el.StemEndY, StemWidth * sp);
        }
    }

    /// <summary>About one staff space per digit; close enough to leave room in a bracket.</summary>
    private static double TupletNumberWidth(int number) => number >= 10 ? 2.2 : 1.1;

    private static double Width(NoteValue value) => value >= NoteValue.Whole ? 1.5 : 1.3;

    /// <summary>The line down the left edge of a system.</summary>
    public static Stroke SystemLine(RenderedSystem system, double sp) => new(system.X, system.Staves[0].Y,
        system.X, system.Staves[^1].Y + system.Staves[^1].Height, ThinBar * sp);

    private static IEnumerable<Stroke> Bar(BarlineType type, double x, bool isStart, double top, double bottom, double sp)
    {
        const double dash = 0.6, dot = 0.2;
        Stroke Line(double centre, double width) => new(x + centre * sp, top, x + centre * sp, bottom, width * sp);
        // Everything lies inside the measure the line belongs to.
        double side = isStart ? 1 : -1;
        double thick = side * ThickBar / 2, thin = side * (ThickBar + BarGap + ThinBar / 2);
        switch (type)
        {
            case BarlineType.None: break;
            case BarlineType.Double:
                yield return Line(0, ThinBar);
                yield return Line(side * (BarGap + ThinBar), ThinBar);
                break;
            case BarlineType.Final or BarlineType.RepeatStart or BarlineType.RepeatEnd:
                yield return Line(thick, ThickBar);
                yield return Line(thin, ThinBar);
                break;
            case BarlineType.Dashed or BarlineType.Dotted:
                double length = type == BarlineType.Dashed ? dash : dot;
                for (double y = top; y < bottom - 0.01; y += 2 * length * sp)
                    yield return new Stroke(x, y, x, Math.Min(bottom, y + length * sp), ThinBar * sp);
                break;
            default:
                yield return Line(0, ThinBar);
                break;
        }
    }

    // ── Symbols ───────────────────────────────────────────────────────

    /// <summary>The curly bracket joining the staves of one instrument, e.g. both piano hands.</summary>
    public static IEnumerable<PlacedSymbol> Braces(RenderedSystem system, IMusicGlyphs font)
    {
        for (int i = 0; i < system.Staves.Count; i++)
        {
            if (!system.Staves[i].JoinsNext) continue;
            int last = i;
            while (last + 1 < system.Staves.Count && system.Staves[last].JoinsNext) last++;
            var (first, bottomStaff) = (system.Staves[i], system.Staves[last]);
            double sp = first.Height / 4, bottom = bottomStaff.Y + bottomStaff.Height;
            var box = font.Bounds(MusicSymbol.Brace);
            double scale = (bottom - first.Y) / ((box.Bottom - box.Top) * sp);
            yield return new PlacedSymbol(MusicSymbol.Brace, system.X - (BraceGap + box.Right * scale) * sp,
                bottom - box.Bottom * scale * sp, Scale: scale);
            i = last;
        }
    }

    /// <summary>Every font symbol of a measure.</summary>
    public static IEnumerable<PlacedSymbol> Symbols(RenderedMeasure m, double top, double sp, IMusicGlyphs font)
    {
        double Y(int position) => YOf(top, sp, position);

        if (m.ShowClef)
        {
            // The reference point sits on the line the clef names (G, F or C).
            var (clef, line) = m.ClefType switch
            {
                ClefType.Bass       => (MusicSymbol.FClef, 7),
                ClefType.Alto       => (MusicSymbol.CClef, 5),
                ClefType.Tenor      => (MusicSymbol.CClef, 7),
                ClefType.Percussion => (MusicSymbol.PercussionClef, 5),
                _                   => (MusicSymbol.GClef, 3)
            };
            yield return new PlacedSymbol(clef, m.ClefX, Y(line));
        }
        if (m.ShowKeySignature)
        {
            // Going back to no sharps or flats is written as naturals cancelling the old key.
            int fifths = m.KeySignature.Fifths != 0 ? m.KeySignature.Fifths : m.CancelledFifths;
            var symbol = m.KeySignature.Fifths == 0 ? MusicSymbol.Natural : fifths > 0 ? MusicSymbol.Sharp : MusicSymbol.Flat;
            // The same pattern sits lower or higher in the other clefs.
            int shift = m.ClefType switch { ClefType.Bass => -2, ClefType.Alto => -1, ClefType.Tenor => 1, _ => 0 };
            for (int i = 0; i < Math.Min(7, Math.Abs(fifths)); i++)
                yield return new PlacedSymbol(symbol, m.KeySignatureX + i * sp, Y((fifths > 0 ? SharpPositions : FlatPositions)[i] + shift));
        }
        if (m.ShowTimeSignature)
        {
            var (upper, lower) = (Digits(m.TimeSignature.Numerator), Digits(m.TimeSignature.Denominator));
            double width = Math.Max(upper.Sum(font.Advance), lower.Sum(font.Advance));
            foreach (var (digits, line) in new[] { (upper, 7), (lower, 3) })
            {
                double x = m.TimeSignatureX + (width - digits.Sum(font.Advance)) / 2 * sp;
                foreach (var digit in digits)
                {
                    yield return new PlacedSymbol(digit, x, Y(line));
                    x += font.Advance(digit) * sp;
                }
            }
        }

        // Dots of a repeat sign; the symbol's reference point is the bottom staff line.
        double dots = RepeatSignWidth * sp, dotWidth = font.Advance(MusicSymbol.RepeatDots) * sp;
        double right = m.X + m.Width, bottom = top + 4 * sp;
        if (m.StartBarline is BarlineType.RepeatStart)
            yield return new PlacedSymbol(MusicSymbol.RepeatDots, m.StartBarlineX + dots - dotWidth, bottom);
        if (m.EndBarline is BarlineType.RepeatEnd)
            yield return new PlacedSymbol(MusicSymbol.RepeatDots, right - dots, bottom);

        foreach (var el in m.Elements)
            foreach (var symbol in el.IsRest ? Rest(el, top, sp, font) : NoteSymbols(el, top, sp, font))
                yield return symbol;

        foreach (var t in m.Tuplets)
        {
            var digits = Digits(t.Number).Select(d => d - MusicSymbol.TimeDigit0 + MusicSymbol.TupletDigit0).ToList();
            double x = (t.StartX + t.EndX) / 2 - digits.Sum(font.Advance) / 2 * sp;
            foreach (var digit in digits)
            {
                var box = font.Bounds(digit);
                yield return new PlacedSymbol(digit, x, t.Y - (box.Top + box.Bottom) / 2 * sp);
                x += font.Advance(digit) * sp;
            }
        }

        foreach (var dynamic in m.Dynamics)
        {
            double x = dynamic.X;
            foreach (var letter in dynamic.Symbol.Select(Letter))
            {
                yield return new PlacedSymbol(letter, x, dynamic.Y + sp);
                x += font.Advance(letter) * sp;
            }
        }
    }

    private static List<MusicSymbol> Digits(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture)
        .Where(char.IsAsciiDigit).Select(c => MusicSymbol.TimeDigit0 + (c - '0')).ToList();

    private static MusicSymbol Letter(char c) => c switch
    {
        'm' => MusicSymbol.DynamicM, 'f' => MusicSymbol.DynamicF, 's' => MusicSymbol.DynamicS,
        'z' => MusicSymbol.DynamicZ, 'r' => MusicSymbol.DynamicR, _ => MusicSymbol.DynamicP
    };

    /// <summary>Centre X and staff position of every notehead of a note or chord.</summary>
    private static IEnumerable<(double X, int Position)> Heads(RenderedNoteElement el) =>
        el.ChordPositions.Select((c, i) => (el.ChordX[i], c.StaffPosition)).Prepend((el.X, el.StaffPosition));

    private static IEnumerable<PlacedSymbol> NoteSymbols(RenderedNoteElement el, double top, double sp, IMusicGlyphs font)
    {
        const double accidentalGap = 0.25, dotGap = 0.4, dotStep = 0.6;
        var head = el.NoteValue >= NoteValue.Whole ? MusicSymbol.NoteheadWhole
            : el.NoteValue == NoteValue.Half ? MusicSymbol.NoteheadHalf : MusicSymbol.NoteheadBlack;
        double half = font.Advance(head) / 2 * sp;
        var heads = Heads(el).ToList();

        foreach (var (x, position) in heads)
            yield return new PlacedSymbol(head, x - half, YOf(top, sp, position), SymbolRole.Notehead, el.NoteId);

        double left = heads.Min(h => h.X) - half - accidentalGap * sp - el.AccidentalShift;
        var accidentals = el.ChordPositions.Select(c => (c.StaffPosition, c.ShowAccidental, c.Accidental))
            .Prepend((el.StaffPosition, el.ShowAccidental, el.Accidental));
        foreach (var (position, show, accidental) in accidentals)
        {
            if (!show) continue;
            var symbol = accidental switch
            {
                Accidental.Sharp => MusicSymbol.Sharp, Accidental.Flat => MusicSymbol.Flat,
                Accidental.DoubleSharp => MusicSymbol.DoubleSharp, Accidental.DoubleFlat => MusicSymbol.DoubleFlat,
                _ => MusicSymbol.Natural
            };
            yield return new PlacedSymbol(symbol, left - font.Advance(symbol) * sp, YOf(top, sp, position));
        }

        // A dot never sits on a staff line: a note on a line gets its dot in the space above, or
        // below if it belongs to a lower voice.
        double dotX = heads.Max(h => h.X) + half + dotGap * sp + el.DotShift;
        int toSpace = el is { SharesStaff: true, Voice: > 1 } ? -1 : 1;
        foreach (int position in heads.Select(h => h.Position % 2 == 0 ? h.Position : h.Position + toSpace).Distinct())
            for (int d = 0; d < el.Dots; d++)
                yield return new PlacedSymbol(MusicSymbol.AugmentationDot, dotX + d * dotStep * sp, YOf(top, sp, position));

        if (el.BeamGroup == 0 && el.Stem is StemDirection.Up or StemDirection.Down && Flag(el.NoteValue) is { } flag)
            yield return new PlacedSymbol(el.Stem == StemDirection.Up ? flag : flag + 1,
                el.StemX - StemWidth / 2 * sp, el.StemEndY);

        if (Mark(el, heads, top, sp, font) is { } mark) yield return mark;
    }

    /// <summary>The flag of an unbeamed note, stem up; stem down is the next symbol.</summary>
    private static MusicSymbol? Flag(NoteValue value) => value switch
    {
        NoteValue.Eighth       => MusicSymbol.Flag8Up,
        NoteValue.Sixteenth    => MusicSymbol.Flag16Up,
        NoteValue.ThirtySecond => MusicSymbol.Flag32Up,
        NoteValue.SixtyFourth  => MusicSymbol.Flag64Up,
        NoteValue.OneTwentyEighth => MusicSymbol.Flag128Up,
        _ => null
    };

    /// <summary>The articulation or ornament of a note.</summary>
    private static PlacedSymbol? Mark(RenderedNoteElement el, List<(double X, int Position)> heads, double top, double sp, IMusicGlyphs font)
    {
        (MusicSymbol Above, MusicSymbol Below)? pair = el.Articulation switch
        {
            Articulation.Staccato      => (MusicSymbol.StaccatoAbove, MusicSymbol.StaccatoBelow),
            Articulation.Staccatissimo => (MusicSymbol.StaccatissimoAbove, MusicSymbol.StaccatissimoBelow),
            Articulation.Accent        => (MusicSymbol.AccentAbove, MusicSymbol.AccentBelow),
            Articulation.Tenuto        => (MusicSymbol.TenutoAbove, MusicSymbol.TenutoBelow),
            Articulation.Marcato       => (MusicSymbol.MarcatoAbove, MusicSymbol.MarcatoBelow),
            Articulation.Fermata       => (MusicSymbol.FermataAbove, MusicSymbol.FermataBelow),
            Articulation.Trill         => (MusicSymbol.Trill, MusicSymbol.Trill),
            Articulation.Mordent       => (MusicSymbol.Mordent, MusicSymbol.Mordent),
            Articulation.Turn          => (MusicSymbol.Turn, MusicSymbol.Turn),
            Articulation.Snap          => (MusicSymbol.SnapPizzicatoAbove, MusicSymbol.SnapPizzicatoBelow),
            _ => null
        };
        if (pair is not var (aboveSymbol, belowSymbol)) return null;

        bool small = el.Articulation is Articulation.Staccato or Articulation.Tenuto;
        bool sideFollowsStem = small || el.Articulation is Articulation.Staccatissimo or Articulation.Accent;
        bool above = el.SharesStaff ? el.Voice == 1 : !sideFollowsStem || el.Stem == StemDirection.Down || (el.Stem == StemDirection.None && el.StaffPosition >= 5);
        var symbol = above ? aboveSymbol : belowSymbol;
        var box = font.Bounds(symbol);
        double x = el.X - (box.Left + box.Right) / 2 * sp;
        int outer = above ? heads.Max(h => h.Position) : heads.Min(h => h.Position);
        double away = above ? -1 : 1, headY = YOf(top, sp, outer);

        bool onStemSide = el.Stem == (above ? StemDirection.Up : StemDirection.Down);
        if (small && !onStemSide) // sits in the next free space, inside the staff if need be
        {
            double centre = headY + away * (outer % 2 == 0 ? 1 : 1.5) * sp;
            return new PlacedSymbol(symbol, x, centre - (box.Top + box.Bottom) / 2 * sp);
        }
        // Everything else stays clear of the staff, the head and the stem.
        const double gap = 0.5;
        double edge = above
            ? Math.Min(top, el.Stem == StemDirection.Up ? el.StemEndY : headY - sp / 2) - gap * sp
            : Math.Max(top + 4 * sp, el.Stem == StemDirection.Down ? el.StemEndY : headY + sp / 2) + gap * sp;
        return new PlacedSymbol(symbol, x, edge - (above ? box.Bottom : box.Top) * sp);
    }

    private static IEnumerable<PlacedSymbol> Rest(RenderedNoteElement el, double top, double sp, IMusicGlyphs font)
    {
        const double dotGap = 0.35, dotStep = 0.6;
        var symbol = el.NoteValue switch
        {
            > NoteValue.Whole => MusicSymbol.RestBreve, NoteValue.Whole => MusicSymbol.RestWhole,
            NoteValue.Half => MusicSymbol.RestHalf, NoteValue.Quarter => MusicSymbol.RestQuarter,
            NoteValue.Eighth => MusicSymbol.Rest8, NoteValue.Sixteenth => MusicSymbol.Rest16,
            NoteValue.ThirtySecond => MusicSymbol.Rest32, NoteValue.SixtyFourth => MusicSymbol.Rest64, _ => MusicSymbol.Rest128
        };
        double half = font.Advance(symbol) / 2 * sp;
        // A whole rest hangs from the fourth line; the others are placed from the middle one.
        // With two voices, both move up or down out of the other's way.
        int moved = el.StaffPosition - 5;
        yield return new PlacedSymbol(symbol, el.X - half, YOf(top, sp, (el.NoteValue == NoteValue.Whole ? 7 : 5) + moved), SymbolRole.Rest, el.NoteId);
        for (int d = 0; d < el.Dots; d++)
            yield return new PlacedSymbol(MusicSymbol.AugmentationDot, el.X + half + (dotGap + d * dotStep) * sp, YOf(top, sp, 6 + moved));
    }
}
