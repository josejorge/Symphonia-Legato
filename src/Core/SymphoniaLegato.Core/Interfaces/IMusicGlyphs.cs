// File: IMusicGlyphs.cs
// Description: The music font contract: which symbols are used, and how to get their outlines and sizes.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.1

namespace SymphoniaLegato.Core.Interfaces;

/// <summary>Symbols taken from the music font. Each value is the symbol's code point in SMuFL,
/// the open standard for music fonts, so another SMuFL font can replace the current one.</summary>
public enum MusicSymbol
{
    Brace = 0xE000, RepeatDots = 0xE043,
    GClef = 0xE050, CClef = 0xE05C, FClef = 0xE062, PercussionClef = 0xE069,
    TimeDigit0 = 0xE080, // digits 1 to 9 follow
    NoteheadWhole = 0xE0A2, NoteheadHalf = 0xE0A3, NoteheadBlack = 0xE0A4,
    AugmentationDot = 0xE1E7,
    Flag8Up = 0xE240, Flag8Down, Flag16Up, Flag16Down, Flag32Up, Flag32Down, Flag64Up, Flag64Down, Flag128Up, Flag128Down,
    Flat = 0xE260, Natural, Sharp, DoubleSharp, DoubleFlat,
    AccentAbove = 0xE4A0, AccentBelow, StaccatoAbove, StaccatoBelow, TenutoAbove, TenutoBelow,
    StaccatissimoAbove, StaccatissimoBelow,
    MarcatoAbove = 0xE4AC, MarcatoBelow,
    FermataAbove = 0xE4C0, FermataBelow,
    RestBreve = 0xE4E2, RestWhole, RestHalf, RestQuarter, Rest8, Rest16, Rest32, Rest64, Rest128,
    DynamicP = 0xE520, DynamicM, DynamicF, DynamicR, DynamicS, DynamicZ,
    Trill = 0xE566, Turn, Mordent = 0xE56D,
    SnapPizzicatoAbove = 0xE631, SnapPizzicatoBelow = 0xE630,
    TupletDigit0 = 0xE880 // digits 1 to 9 follow
}

/// <summary>Outlines and sizes of the music font's symbols.</summary>
public interface IMusicGlyphs
{
    /// <summary>Outline units per staff space.</summary>
    const double UnitsPerSpace = 100;

    /// <summary>The symbol's outline as SVG path data. Y grows downwards, and (0, 0) is the
    /// symbol's reference point: its left edge, on the line or note it belongs to.</summary>
    string Outline(MusicSymbol symbol);

    /// <summary>How far the next symbol is placed, in staff spaces.</summary>
    double Advance(MusicSymbol symbol);

    /// <summary>Edges of the drawn shape, in staff spaces from the reference point.</summary>
    (double Left, double Top, double Right, double Bottom) Bounds(MusicSymbol symbol);
}
