// File: SymbolShapes.cs
// Description: The music font's symbols as drawable shapes, shared by the sheet and the buttons that show notation.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia.Media;
using SymphoniaLegato.Core.Interfaces;

namespace SymphoniaLegato.Rendering;

public static class SymbolShapes
{
    private static readonly Dictionary<MusicSymbol, Geometry> Shapes = [];

    /// <summary>The outline in font units (<see cref="IMusicGlyphs.UnitsPerSpace"/> per staff space).</summary>
    public static Geometry Of(MusicSymbol symbol)
    {
        if (!Shapes.TryGetValue(symbol, out var shape))
            // F1: overlapping parts of an outline are filled, as in fonts and in SVG.
            Shapes[symbol] = shape = Geometry.Parse("F1 " + LelandGlyphs.Instance.Outline(symbol));
        return shape;
    }
}
