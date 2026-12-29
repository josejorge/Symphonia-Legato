// File: LelandGlyphs.cs
// Description: Reads symbol outlines and sizes from the embedded Leland music font.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using System.Collections.Concurrent;
using SkiaSharp;
using SymphoniaLegato.Core.Interfaces;

namespace SymphoniaLegato.Rendering;

/// <summary>
/// The Leland font (SIL Open Font License, see Fonts/Leland-LICENSE.txt). Symbols are drawn as
/// outlines, not text: exported SVG files then look right on machines without the font.
/// </summary>
public sealed class LelandGlyphs : IMusicGlyphs
{
    private const string Resource = "Leland.otf";
    /// <summary>In every SMuFL font the font size equals four staff spaces.</summary>
    private const float SpacesPerEm = 4;

    public static LelandGlyphs Instance { get; } = new();

    private sealed record Glyph(string Outline, double Advance, (double, double, double, double) Bounds);

    private readonly SKTypeface _typeface;
    private readonly ConcurrentDictionary<MusicSymbol, Glyph> _glyphs = new();

    private LelandGlyphs()
    {
        using var stream = typeof(LelandGlyphs).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException($"The music font {Resource} is missing from the program.");
        _typeface = SKTypeface.FromStream(stream);
    }

    public string Outline(MusicSymbol symbol) => Get(symbol).Outline;
    public double Advance(MusicSymbol symbol) => Get(symbol).Advance;
    public (double Left, double Top, double Right, double Bottom) Bounds(MusicSymbol symbol) => Get(symbol).Bounds;

    /// <summary>True if the font has this symbol.</summary>
    public bool Contains(MusicSymbol symbol) => _typeface.GetGlyph((int)symbol) != 0;

    private Glyph Get(MusicSymbol symbol) => _glyphs.GetOrAdd(symbol, s =>
    {
        const double units = IMusicGlyphs.UnitsPerSpace;
        using var font = new SKFont(_typeface, (float)(SpacesPerEm * units));
        ushort id = font.GetGlyph((int)s);
        using var path = font.GetGlyphPath(id);
        var box = path.TightBounds;
        return new Glyph(path.ToSvgPathData(), font.MeasureText(new[] { id }) / units,
            (box.Left / units, box.Top / units, box.Right / units, box.Bottom / units));
    });
}
