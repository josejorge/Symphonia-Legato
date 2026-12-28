// File: SvgPageRenderer.cs
// Description: Draws one laid-out page as SVG elements: dark ink on white paper. Used by ScoreSvgExporter.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using System.Globalization;
using System.Text;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.ImportExport;

/// <summary>
/// Turns a <see cref="RenderedPage"/> into SVG elements. Every coordinate comes from the
/// layout engine, so the output matches the screen; "sp" is one staff space in pixels.
/// </summary>
internal static class SvgPageRenderer
{
    private const string Ink = "#111111", Paper = "#FFFFFF";
    private const string TextFont = "Inter,sans-serif", MusicFont = "Segoe UI Symbol, Noto Music, serif";
    // Notehead radii in staff spaces, as on screen.
    private const double HeadRx = 0.62, HeadRy = 0.46;

    // Staff positions of F C G D A E B sharps and B E A D G C F flats in treble clef.
    private static readonly int[] SharpPositions = [9, 6, 10, 7, 4, 8, 5];
    private static readonly int[] FlatPositions  = [5, 8, 4, 7, 3, 6, 2];

    public static void Draw(StringBuilder sb, RenderedPage page)
    {
        double w = page.WidthPx, sp = page.StaffSpace;
        Rect(sb, 0, 0, w, page.HeightPx);

        double margin = page.Systems.Count > 0 ? page.Systems[0].X : 0;
        if (page.Title.Length > 0)    Text(sb, page.Title, w / 2, page.TitleY + 2.4 * sp, sp * 2.4, "middle", bold: true);
        if (page.Subtitle.Length > 0) Text(sb, page.Subtitle, w / 2, page.TitleY + 4.4 * sp, sp * 1.4, "middle");
        if (page.Composer.Length > 0) Text(sb, page.Composer, w - margin, page.TitleY + 5.2 * sp, sp * 1.3, "end");

        foreach (var system in page.Systems)
        {
            if (system.Staves.Count > 1) // ties both hands together
                Line(sb, system.X, system.Staves[0].Y, system.X, system.Staves[^1].Y + system.Staves[^1].Height, 1.2);
            foreach (var staff in system.Staves)
            foreach (var measure in staff.Measures)
                DrawMeasure(sb, measure, staff.Y, staff.Height / 4.0);
        }
    }

    private static void DrawMeasure(StringBuilder sb, RenderedMeasure m, double top, double sp)
    {
        double YOf(int position) => top + (9 - position) * sp / 2;
        double bottom = top + 4 * sp;

        for (int line = 0; line < 5; line++)
            Line(sb, m.X, top + line * sp, m.X + m.Width, top + line * sp, 0.8);
        if (m.StartBarline != BarlineType.Single) DrawBarline(sb, m.StartBarline, m.X, top, sp);
        DrawBarline(sb, m.EndBarline, m.X + m.Width, top, sp);

        if (m.ShowClef)
        {
            // The glyph's baseline sits on the line the clef names (G, F or C).
            var (glyph, y) = m.ClefType switch
            {
                ClefType.Bass  => ("𝄢", top + sp),
                ClefType.Alto  => ("𝄡", top + 2 * sp),
                ClefType.Tenor => ("𝄡", top + sp),
                _              => ("𝄞", top + 3 * sp)
            };
            Text(sb, glyph, m.ClefX, y, sp * 4, "start", MusicFont);
        }
        if (m.ShowKeySignature)
        {
            // Going back to no sharps or flats is written as naturals cancelling the old key.
            int fifths = m.KeySignature.Fifths != 0 ? m.KeySignature.Fifths : m.CancelledFifths;
            string symbol = m.KeySignature.Fifths == 0 ? "♮" : fifths > 0 ? "♯" : "♭";
            int shift = m.ClefType switch { ClefType.Bass => -2, ClefType.Alto => -1, ClefType.Tenor => 1, _ => 0 };
            for (int i = 0; i < Math.Min(7, Math.Abs(fifths)); i++)
                Text(sb, symbol, m.KeySignatureX + i * sp,
                    YOf((fifths > 0 ? SharpPositions : FlatPositions)[i] + shift) + sp * 0.6, sp * 2, "start", MusicFont);
        }
        if (m.ShowTimeSignature)
        {
            Text(sb, m.TimeSignature.Numerator.ToString(), m.TimeSignatureX, top + 1.8 * sp, sp * 2.2, "start", bold: true);
            Text(sb, m.TimeSignature.Denominator.ToString(), m.TimeSignatureX, top + 3.8 * sp, sp * 2.2, "start", bold: true);
        }

        foreach (var beam in m.Beams)
            Line(sb, beam.StartX, beam.StartY, beam.EndX, beam.EndY, beam.Thickness);

        foreach (var el in m.Elements)
        {
            if (el.IsRest) DrawRest(sb, el, top, sp);
            else DrawNote(sb, el, YOf, sp);
            foreach (var (verse, text, _) in el.Lyrics)
                Text(sb, text, el.X, bottom + sp * (2.4 + verse * 1.6), sp * 1.2, "middle");
        }

        foreach (var hp in m.Hairpins)
        {
            double open = sp * 0.6;
            var (narrow, wide) = hp.Type == HairpinType.Crescendo ? (hp.StartX, hp.EndX) : (hp.EndX, hp.StartX);
            Line(sb, narrow, hp.Y, wide, hp.Y - open, 1);
            Line(sb, narrow, hp.Y, wide, hp.Y + open, 1);
        }
        foreach (var c in m.Slurs)
            Curve(sb, $"M {F(c.StartX)} {F(c.StartY)} C {F(c.Cp1X)} {F(c.Cp1Y)} {F(c.Cp2X)} {F(c.Cp2Y)} {F(c.EndX)} {F(c.EndY)}", 1.5);
        foreach (var d in m.Dynamics)
            Text(sb, d.Symbol, d.X, d.Y + sp, sp * 1.6, "start", bold: true);
        foreach (var t in m.TempoMarkings)
            Text(sb, t.BPM.HasValue ? $"{t.Text} ♩ = {t.BPM}".Trim() : t.Text, t.X, t.Y + sp, sp * 1.3, "start", bold: true);
    }

    private static void DrawNote(StringBuilder sb, RenderedNoteElement el, Func<int, double> yOf, double sp)
    {
        void Head(double x, int position, bool showAccidental, Accidental accidental, double accidentalX)
        {
            double y = yOf(position);
            foreach (int ledger in RenderedNoteElement.LedgerPositions(position))
                Line(sb, x - sp * 1.02, yOf(ledger), x + sp * 1.02, yOf(ledger), 0.8);
            if (showAccidental)
                Text(sb, accidental switch
                {
                    Accidental.Sharp => "♯", Accidental.Flat => "♭", Accidental.DoubleSharp => "𝄪",
                    Accidental.DoubleFlat => "♭♭", _ => "♮"
                }, accidentalX - sp * 0.8, y + sp * 0.6, sp * 2, "end", MusicFont);
            Ellipse(sb, x, y, HeadRx * sp, HeadRy * sp);
            if (el.NoteValue >= NoteValue.Half) // half notes and longer are hollow
                Ellipse(sb, x, y, HeadRx * sp * 0.62, HeadRy * sp * 0.62, Paper);
        }

        Head(el.X, el.StaffPosition, el.ShowAccidental, el.Accidental, el.X);
        for (int i = 0; i < el.ChordPositions.Count; i++)
        {
            var (position, show, accidental) = el.ChordPositions[i];
            Head(el.ChordX[i], position, show, accidental, Math.Min(el.X, el.ChordX[i]));
        }

        // A dot never sits on a staff line: notes on a line get theirs in the space above.
        double dotY = yOf(el.StaffPosition % 2 == 0 ? el.StaffPosition : el.StaffPosition + 1);
        for (int d = 0; d < el.Dots; d++)
            Ellipse(sb, el.X + sp * (1.2 + d * 0.5), dotY, sp * 0.18, sp * 0.18);

        if (el.Stem is not (StemDirection.Up or StemDirection.Down)) return;
        Line(sb, el.StemX, el.StemStartY, el.StemX, el.StemEndY, 1.2);
        if (el.BeamGroup > 0) return; // beamed notes have no flags
        int flags = el.NoteValue switch
        {
            NoteValue.Eighth => 1, NoteValue.Sixteenth => 2, NoteValue.ThirtySecond => 3, NoteValue.SixtyFourth => 4, _ => 0
        };
        double dir = el.Stem == StemDirection.Up ? 1 : -1; // flags curl back towards the notehead
        for (int f = 0; f < flags; f++)
            Curve(sb, $"M {F(el.StemX)} {F(el.StemEndY + dir * f * sp * 0.75)} " +
                      $"q {F(sp * 0.2)} {F(dir * sp * 0.8)} {F(sp)} {F(dir * sp * 1.6)}", sp * 0.2);
    }

    private static void DrawRest(StringBuilder sb, RenderedNoteElement el, double top, double sp)
    {
        switch (el.NoteValue)
        {
            case >= NoteValue.Whole: // hangs from the fourth line
                Rect(sb, el.X - sp * 0.6, top + sp, sp * 1.2, sp * 0.5, Ink);
                break;
            case NoteValue.Half: // sits on the middle line
                Rect(sb, el.X - sp * 0.6, top + sp * 1.5, sp * 1.2, sp * 0.5, Ink);
                break;
            default:
                string glyph = el.NoteValue switch
                {
                    NoteValue.Quarter => "𝄽", NoteValue.Eighth => "𝄾", NoteValue.Sixteenth => "𝄿", _ => "𝅀"
                };
                Text(sb, glyph, el.X, top + sp * 2.8, sp * 3, "middle", MusicFont);
                break;
        }
    }

    private static void DrawBarline(StringBuilder sb, BarlineType type, double x, double top, double sp)
    {
        void Bar(double at, double width) => Line(sb, at, top, at, top + 4 * sp, width);
        void Dots(double at)
        {
            Ellipse(sb, at, top + sp * 1.5, sp * 0.2, sp * 0.2);
            Ellipse(sb, at, top + sp * 2.5, sp * 0.2, sp * 0.2);
        }
        switch (type)
        {
            case BarlineType.None: break;
            case BarlineType.Double:      Bar(x - sp * 0.5, 1); Bar(x, 1); break;
            case BarlineType.Final:       Bar(x - sp * 0.7, 1); Bar(x - sp * 0.2, sp * 0.4); break;
            case BarlineType.RepeatStart: Bar(x + sp * 0.2, sp * 0.4); Bar(x + sp * 0.7, 1); Dots(x + sp * 1.2); break;
            case BarlineType.RepeatEnd:   Dots(x - sp * 1.2); Bar(x - sp * 0.7, 1); Bar(x - sp * 0.2, sp * 0.4); break;
            case BarlineType.RepeatBoth:  Dots(x - sp * 1.2); Bar(x, sp * 0.4); Dots(x + sp * 1.2); break;
            default: Bar(x, 1.2); break;
        }
    }

    // ── SVG element builders ──────────────────────────────────────────

    private static void Line(StringBuilder sb, double x1, double y1, double x2, double y2, double width) =>
        sb.AppendLine($"  <line x1=\"{F(x1)}\" y1=\"{F(y1)}\" x2=\"{F(x2)}\" y2=\"{F(y2)}\" stroke=\"{Ink}\" stroke-width=\"{F(width)}\"/>");

    private static void Curve(StringBuilder sb, string path, double width) =>
        sb.AppendLine($"  <path d=\"{path}\" fill=\"none\" stroke=\"{Ink}\" stroke-width=\"{F(width)}\"/>");

    private static void Rect(StringBuilder sb, double x, double y, double w, double h, string fill = Paper) =>
        sb.AppendLine($"  <rect x=\"{F(x)}\" y=\"{F(y)}\" width=\"{F(w)}\" height=\"{F(h)}\" fill=\"{fill}\"/>");

    private static void Ellipse(StringBuilder sb, double cx, double cy, double rx, double ry, string fill = Ink) =>
        sb.AppendLine($"  <ellipse cx=\"{F(cx)}\" cy=\"{F(cy)}\" rx=\"{F(rx)}\" ry=\"{F(ry)}\" fill=\"{fill}\"/>");

    private static void Text(StringBuilder sb, string content, double x, double y, double size, string anchor,
        string font = TextFont, bool bold = false) =>
        sb.AppendLine($"  <text x=\"{F(x)}\" y=\"{F(y)}\" font-family=\"{font}\" font-size=\"{F(size)}\" " +
                      $"font-weight=\"{(bold ? "bold" : "normal")}\" fill=\"{Ink}\" text-anchor=\"{anchor}\">" +
                      $"{System.Security.SecurityElement.Escape(content)}</text>");

    internal static string F(double v) => v.ToString("F2", CultureInfo.InvariantCulture);
}
