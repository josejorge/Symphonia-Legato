// File: SvgPageRenderer.cs
// Description: Draws one laid-out page as SVG elements: dark ink on white paper. Used by ScoreSvgExporter.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 2.0.0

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
    private const string TextFont = "Inter,sans-serif";
    public static void Draw(StringBuilder sb, RenderedPage page, IMusicGlyphs font)
    {
        double w = page.WidthPx, sp = page.StaffSpace;
        Rect(sb, 0, 0, w, page.HeightPx);

        double margin = page.Systems.Count > 0 ? page.Systems[0].X : 0;
        if (page.Title.Length > 0)    Text(sb, page.Title, w / 2, page.TitleY + 2.4 * sp, sp * 2.4, "middle", bold: true);
        if (page.Subtitle.Length > 0) Text(sb, page.Subtitle, w / 2, page.TitleY + 4.4 * sp, sp * 1.4, "middle");
        if (page.Composer.Length > 0) Text(sb, page.Composer, w - margin, page.TitleY + 5.2 * sp, sp * 1.3, "end");

        foreach (var system in page.Systems)
        {
            if (system.Staves.Count > 1)
            {
                double space = system.Staves[0].Height / 4.0;
                Line(sb, Engraving.SystemLine(system, space));
                foreach (var brace in Engraving.Braces(system, font)) Symbol(sb, brace, space, font);
            }
            for (int i = 0; i < system.Staves.Count; i++)
            {
                var staff = system.Staves[i];
                double barBottom = staff.JoinsNext ? system.Staves[i + 1].Y : staff.Y + staff.Height;
                foreach (var measure in staff.Measures)
                    DrawMeasure(sb, measure, staff.Y, staff.Height / 4.0, barBottom, font);
            }
        }
    }

    private static void DrawMeasure(StringBuilder sb, RenderedMeasure m, double top, double sp, double barBottom, IMusicGlyphs font)
    {
        double bottom = top + 4 * sp;

        for (int line = 0; line < 5; line++)
            Line(sb, m.X, top + line * sp, m.X + m.Width, top + line * sp, Engraving.StaffLine(sp));
        foreach (var stroke in Engraving.Strokes(m, top, sp, barBottom)) Line(sb, stroke);
        foreach (var beam in m.Beams)
            Line(sb, beam.StartX, beam.StartY, beam.EndX, beam.EndY, beam.Thickness);
        foreach (var symbol in Engraving.Symbols(m, top, sp, font)) Symbol(sb, symbol, sp, font);
        foreach (var el in m.Elements)
            foreach (var (verse, text, _) in el.Lyrics)
                Text(sb, text, el.X, bottom + sp * (verse * 1.4), sp, "middle");
        if (m.Ending is { IsFirst: true } ending)
            Text(sb, ending.Text, m.X + sp * 0.4, top - (Engraving.EndingHeight - 1.4) * sp, sp * 1.3, "start");

        foreach (var hp in m.Hairpins)
        {
            double open = sp * 0.6;
            var (narrow, wide) = hp.Type == HairpinType.Crescendo ? (hp.StartX, hp.EndX) : (hp.EndX, hp.StartX);
            Line(sb, narrow, hp.Y, wide, hp.Y - open, 1);
            Line(sb, narrow, hp.Y, wide, hp.Y + open, 1);
        }
        foreach (var c in m.Slurs)
            Curve(sb, $"M {F(c.StartX)} {F(c.StartY)} C {F(c.Cp1X)} {F(c.Cp1Y)} {F(c.Cp2X)} {F(c.Cp2Y)} {F(c.EndX)} {F(c.EndY)}", 1.5);
        foreach (var t in m.TempoMarkings)
            Text(sb, t.BPM.HasValue ? $"{t.Text} ♩ = {t.BPM}".Trim() : t.Text, t.X, t.Y + sp, sp * 1.3, "start", bold: true);
    }

    // ── SVG element builders ──────────────────────────────────────────

    private static void Line(StringBuilder sb, Stroke s) => Line(sb, s.X1, s.Y1, s.X2, s.Y2, s.Width);

    /// <summary>A music symbol as an outline. Noteheads are labelled for scripts and tests.</summary>
    private static void Symbol(StringBuilder sb, PlacedSymbol s, double sp, IMusicGlyphs font) =>
        sb.AppendLine($"  <path {(s.Role == SymbolRole.Notehead ? "class=\"notehead\" " : "")}transform=\"translate({F(s.X)} {F(s.Y)}) " +
                      $"scale({(sp / IMusicGlyphs.UnitsPerSpace * s.Scale).ToString("0.#####", CultureInfo.InvariantCulture)})\" " +
                      $"d=\"{font.Outline(s.Symbol)}\" fill=\"{Ink}\"/>");

    private static void Line(StringBuilder sb, double x1, double y1, double x2, double y2, double width) =>
        sb.AppendLine($"  <line x1=\"{F(x1)}\" y1=\"{F(y1)}\" x2=\"{F(x2)}\" y2=\"{F(y2)}\" stroke=\"{Ink}\" stroke-width=\"{F(width)}\"/>");

    private static void Curve(StringBuilder sb, string path, double width) =>
        sb.AppendLine($"  <path d=\"{path}\" fill=\"none\" stroke=\"{Ink}\" stroke-width=\"{F(width)}\"/>");

    private static void Rect(StringBuilder sb, double x, double y, double w, double h, string fill = Paper) =>
        sb.AppendLine($"  <rect x=\"{F(x)}\" y=\"{F(y)}\" width=\"{F(w)}\" height=\"{F(h)}\" fill=\"{fill}\"/>");

    private static void Text(StringBuilder sb, string content, double x, double y, double size, string anchor,
        string font = TextFont, bool bold = false) =>
        sb.AppendLine($"  <text x=\"{F(x)}\" y=\"{F(y)}\" font-family=\"{font}\" font-size=\"{F(size)}\" " +
                      $"font-weight=\"{(bold ? "bold" : "normal")}\" fill=\"{Ink}\" text-anchor=\"{anchor}\">" +
                      $"{System.Security.SecurityElement.Escape(content)}</text>");

    internal static string F(double v) => v.ToString("F2", CultureInfo.InvariantCulture);
}
