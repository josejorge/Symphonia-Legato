// File: ScorePngExporter.cs
// Description: Renders score pages to PNG bytes via Avalonia off-screen rendering; source images for the PDF exporter.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-02
// Last edit date: 2026-12-28
// Version: 1.1.0

using Avalonia;
using Avalonia.Media.Imaging;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.Rendering;

namespace SymphoniaLegato.Desktop.Services;

/// <summary>
/// Renders score pages to PNG byte arrays using Avalonia's off-screen renderer.
/// Must be called on the UI thread. The output byte arrays can be embedded
/// in a PDF by <see cref="SymphoniaLegato.PdfEngine.ScorePdfExporter"/>.
/// </summary>
public sealed class ScorePngExporter
{
    private readonly ILayoutEngine _layout;

    public ScorePngExporter(ILayoutEngine layout) => _layout = layout;

    /// <summary>Returns one PNG per page, at the given DPI and zoom.</summary>
    public IReadOnlyList<byte[]> ExportAllPages(Score score, double dpi = 150, double zoom = 1.0)
    {
        var options = new LayoutOptions { ForPrinting = true, Zoom = zoom };
        var layoutResult = _layout.ComputeLayout(score, options);
        var pages = new List<byte[]>(layoutResult.Pages.Count);

        foreach (var page in layoutResult.Pages)
        {
            var png = RenderPage(page, dpi);
            pages.Add(png);
        }

        return pages;
    }

    /// <summary>Returns a single PNG for a specific page number (1-based).</summary>
    public byte[] ExportPage(Score score, int pageNumber = 1, double dpi = 150, double zoom = 1.0)
    {
        var options = new LayoutOptions { ForPrinting = true, Zoom = zoom };
        var layoutResult = _layout.ComputePageLayout(score, options, pageNumber);

        if (layoutResult.Pages.Count == 0)
            throw new InvalidOperationException($"Page {pageNumber} does not exist in the score.");

        return RenderPage(layoutResult.Pages[0], dpi);
    }

    private static byte[] RenderPage(RenderedPage page, double dpi)
    {
        // The layout is in 1/96" units; the bitmap's DPI does the scaling. Scaling both
        // used to push the right and bottom of every page off the image.
        double w = page.WidthPx, h = page.HeightPx;
        var pixels = new PixelSize(Math.Max(1, (int)Math.Round(w * dpi / 96)), Math.Max(1, (int)Math.Round(h * dpi / 96)));

        var canvas = new ScoreCanvas
        {
            LayoutResult = new LayoutResult { Pages = [page] }, // this page only
            ShowPageChrome = false,
            ShowHandColoring = false
        };

        canvas.Measure(new Size(w, h));
        canvas.Arrange(new Rect(0, 0, w, h));

        var bitmap = new RenderTargetBitmap(pixels, new Vector(dpi, dpi));
        bitmap.Render(canvas);

        using var ms = new MemoryStream();
        bitmap.Save(ms);
        return ms.ToArray();
    }
}
