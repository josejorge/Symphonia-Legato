// File: ScoreSvgExporter.cs
// Description: Generates SVG output from a LayoutResult, matching the on-screen rendering pixel-for-pixel at zoom=1.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-02
// Last edit date: 2026-12-28
// Version: 2.1.0

using System.Text;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.ImportExport;

/// <summary>
/// Exports a score page as an SVG document by walking the LayoutResult tree.
/// All coordinates are taken directly from the layout engine so the output
/// matches the on-screen appearance pixel-for-pixel (at zoom=1).
/// </summary>
public sealed class ScoreSvgExporter
{
    private readonly ILayoutEngine _layout;

    private readonly IMusicGlyphs _font;

    public ScoreSvgExporter(ILayoutEngine layout, IMusicGlyphs font) => (_layout, _font) = (layout, font);

    /// <summary>Exports one page of the score to an SVG string.</summary>
    public string ExportPage(Score score, LayoutOptions? options = null, int pageNumber = 1)
    {
        options ??= new LayoutOptions { ForPrinting = true, Zoom = 1.0 };
        var result = _layout.ComputePageLayout(score, options, pageNumber);

        if (result.Pages.Count == 0)
            return "<svg xmlns=\"http://www.w3.org/2000/svg\"/>";

        var page = result.Pages[0];
        var sb = new StringBuilder();
        double w = page.WidthPx;
        double h = page.HeightPx;

        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine($"<svg xmlns=\"http://www.w3.org/2000/svg\" " +
                      $"width=\"{SvgPageRenderer.F(w)}\" height=\"{SvgPageRenderer.F(h)}\" " +
                      $"viewBox=\"0 0 {SvgPageRenderer.F(w)} {SvgPageRenderer.F(h)}\">");

        SvgPageRenderer.Draw(sb, page, _font);

        sb.AppendLine("</svg>");
        return sb.ToString();
    }

    /// <summary>Exports every page, in order.</summary>
    public IReadOnlyList<string> ExportAllPages(Score score, LayoutOptions? options = null)
    {
        options ??= new LayoutOptions { ForPrinting = true, Zoom = 1.0 };
        int pages = _layout.ComputeLayout(score, options).Pages.Count;
        return Enumerable.Range(1, pages).Select(n => ExportPage(score, options, n)).ToList();
    }

    /// <summary>Exports all pages and saves them to a directory as SVG files.</summary>
    public async Task ExportAllPagesAsync(Score score, string outputDir, LayoutOptions? options = null)
    {
        Directory.CreateDirectory(outputDir);
        var pages = ExportAllPages(score, options);
        for (int i = 0; i < pages.Count; i++)
            await File.WriteAllTextAsync(Path.Combine(outputDir, $"page_{i + 1:D2}.svg"), pages[i]);
    }
}
