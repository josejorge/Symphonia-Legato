// File: TilePictures.cs
// Description: The pieces of notation shown on buttons: notes, rests, accidentals, clefs, signatures, bar lines, marks and dynamics.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.Rendering;

namespace SymphoniaLegato.Desktop.Controls;

/// <summary>Built with <see cref="Engraving"/> wherever the sheet has the same thing, so a
/// button always looks like what it writes.</summary>
public static class TilePictures
{
    private static LelandGlyphs Font => LelandGlyphs.Instance;

    // ── Pen tray ──────────────────────────────────────────────────────
    public static TilePicture Whole { get; }         = Note(NoteValue.Whole);
    public static TilePicture Half { get; }          = Note(NoteValue.Half);
    public static TilePicture Quarter { get; }       = Note(NoteValue.Quarter);
    public static TilePicture Eighth { get; }        = Note(NoteValue.Eighth);
    public static TilePicture Sixteenth { get; }     = Note(NoteValue.Sixteenth);
    public static TilePicture ThirtySecond { get; }  = Note(NoteValue.ThirtySecond);
    public static TilePicture Dotted { get; }        = Note(NoteValue.Quarter, dots: 1);
    public static TilePicture Rest { get; }          = One(MusicSymbol.RestQuarter);
    public static TilePicture Sharp { get; }         = One(MusicSymbol.Sharp);
    public static TilePicture Flat { get; }          = One(MusicSymbol.Flat);
    public static TilePicture Natural { get; }       = One(MusicSymbol.Natural);

    // ── Note card ─────────────────────────────────────────────────────
    public static TilePicture Staccato { get; } = Mark(MusicSymbol.StaccatoAbove);
    public static TilePicture Accent { get; }   = Mark(MusicSymbol.AccentAbove);
    public static TilePicture Tenuto { get; }   = Mark(MusicSymbol.TenutoAbove);
    public static TilePicture Marcato { get; }  = Mark(MusicSymbol.MarcatoAbove);
    public static TilePicture Fermata { get; }  = Mark(MusicSymbol.FermataAbove);

    private static TilePicture One(MusicSymbol symbol) => new([new PlacedSymbol(symbol, 0, 0)], []);

    private static TilePicture Of(RenderedMeasure m, bool onStaff, string? label = null, double labelY = 0) =>
        new(Engraving.Symbols(m, 0, 1, Font).ToList(), Engraving.Strokes(m, 0, 1, StaffBottom).ToList(), onStaff, label, labelY);

    private const double StaffBottom = 4;
    private const double Enlarged = 1.5;

    private static TilePicture Note(NoteValue value, int dots = 0)
    {
        const double headY = 3, stemLength = 3.5, halfStem = 0.06; // on the second line, stem up
        double stemX = Font.Advance(MusicSymbol.NoteheadBlack) / 2 - halfStem;
        bool stem = value < NoteValue.Whole;
        return Of(new RenderedMeasure
        {
            EndBarline = BarlineType.None,
            Elements = [new RenderedNoteElement
            {
                Y = headY, StaffPosition = 3, NoteValue = value, Dots = dots, Stem = stem ? StemDirection.Up : StemDirection.None,
                StemX = stemX, StemStartY = headY, StemEndY = headY - stemLength
            }]
        }, onStaff: false);
    }

    /// <summary>An articulation or ornament over a notehead.</summary>
    public static TilePicture Mark(MusicSymbol symbol)
    {
        const double gap = 0.55;
        var (head, box) = (Font.Bounds(MusicSymbol.NoteheadBlack), Font.Bounds(symbol));
        double x = (head.Left + head.Right) / 2 - (box.Left + box.Right) / 2;
        return new([new PlacedSymbol(MusicSymbol.NoteheadBlack, 0, 0), new PlacedSymbol(symbol, x, head.Top - gap - box.Bottom)], [], Size: Enlarged);
    }

    public static TilePicture Dynamic(DynamicLevel level) => Of(new RenderedMeasure
    {
        EndBarline = BarlineType.None, Dynamics = [new RenderedDynamic { Symbol = new Dynamic { Level = level }.Symbol }]
    }, onStaff: false) with { Size = Enlarged };

    public static TilePicture Hairpin(HairpinType type)
    {
        const double length = 5, opening = 0.8, width = 0.16;
        var (left, right) = type == HairpinType.Crescendo ? (0.0, opening) : (opening, 0.0);
        return new([], [new Stroke(0, -left, length, -right, width), new Stroke(0, left, length, right, width)], Size: Enlarged);
    }

    public static TilePicture Clef(ClefType type) =>
        Of(new RenderedMeasure { EndBarline = BarlineType.None, ShowClef = true, ClefType = type }, onStaff: true);

    /// <summary>In treble clef. C major shows the clef alone, as it has nothing of its own.</summary>
    public static TilePicture Key(int fifths) => Of(new RenderedMeasure
    {
        EndBarline = BarlineType.None, ShowKeySignature = true, KeySignature = new KeySignature(fifths, Mode.Major), ShowClef = fifths == 0
    }, onStaff: true);

    public static TilePicture Time(int beats, int unit) => Of(new RenderedMeasure
    {
        EndBarline = BarlineType.None, ShowTimeSignature = true, TimeSignature = new TimeSignature(beats, unit)
    }, onStaff: true);

    public static TilePicture Bar(BarlineType type) => type == BarlineType.RepeatStart
        ? Of(new RenderedMeasure { StartBarline = type, EndBarline = BarlineType.None }, onStaff: true)
        : Of(new RenderedMeasure { EndBarline = type }, onStaff: true);

    public static TilePicture Ending(int number) => Of(new RenderedMeasure
    {
        Width = 7, EndBarline = BarlineType.None, Ending = new RenderedEnding($"{number}.", IsFirst: true, IsLast: true, IsClosed: number == 1)
    }, onStaff: true, $"{number}.", -Engraving.EndingHeight + 0.3);
}
