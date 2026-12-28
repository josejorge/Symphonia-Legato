// File: MusicXmlNames.cs
// Description: Two-way mapping between domain enums and MusicXML element names, shared by the exporter and importer so they cannot disagree.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.ImportExport;

/// <summary>Names used on both sides of the MusicXML round trip.</summary>
internal static class MusicXmlNames
{
    private static readonly (NoteValue Value, string Name)[] NoteTypes =
    [
        (NoteValue.Maxima, "maxima"), (NoteValue.Long, "long"), (NoteValue.Breve, "breve"), (NoteValue.Whole, "whole"),
        (NoteValue.Half, "half"), (NoteValue.Quarter, "quarter"), (NoteValue.Eighth, "eighth"), (NoteValue.Sixteenth, "16th"),
        (NoteValue.ThirtySecond, "32nd"), (NoteValue.SixtyFourth, "64th"), (NoteValue.OneTwentyEighth, "128th")
    ];

    public static string NoteType(NoteValue value) => NoteTypes.First(t => t.Value == value).Name;

    public static NoteValue? NoteTypeOf(string? name) =>
        NoteTypes.Where(t => t.Name == name).Select(t => (NoteValue?)t.Value).FirstOrDefault();

    // Element path below <notations>.
    private static readonly (Articulation Value, string[] Path)[] Articulations =
    [
        (Articulation.Staccato, ["articulations", "staccato"]),
        (Articulation.Staccatissimo, ["articulations", "staccatissimo"]),
        (Articulation.Accent, ["articulations", "accent"]),
        (Articulation.Tenuto, ["articulations", "tenuto"]),
        (Articulation.Marcato, ["articulations", "strong-accent"]),
        (Articulation.Fermata, ["fermata"]),
        (Articulation.Trill, ["ornaments", "trill-mark"]),
        (Articulation.Mordent, ["ornaments", "mordent"]),
        (Articulation.Turn, ["ornaments", "turn"]),
        (Articulation.Snap, ["technical", "snap-pizzicato"])
    ];

    public static string[]? ArticulationPath(Articulation value) =>
        Articulations.FirstOrDefault(a => a.Value == value).Path;

    public static Articulation ArticulationOf(string elementName) =>
        Articulations.FirstOrDefault(a => a.Path[^1] == elementName).Value;

    private static readonly (BarlineType Type, string Style, string? Repeat)[] Barlines =
    [
        (BarlineType.Double, "light-light", null), (BarlineType.Final, "light-heavy", null),
        (BarlineType.RepeatStart, "heavy-light", "forward"), (BarlineType.RepeatEnd, "light-heavy", "backward"),
        (BarlineType.RepeatBoth, "heavy-heavy", "backward"),
        (BarlineType.Dashed, "dashed", null), (BarlineType.Dotted, "dotted", null), (BarlineType.None, "none", null)
    ];

    public static (string Style, string? Repeat) Barline(BarlineType type)
    {
        var match = Barlines.First(b => b.Type == type);
        return (match.Style, match.Repeat);
    }

    /// <summary>A repeat sign wins over the line style: other programs combine them freely.</summary>
    public static BarlineType BarlineOf(string? style, string? repeat) => repeat switch
    {
        "forward"  => BarlineType.RepeatStart,
        "backward" => style == "heavy-heavy" ? BarlineType.RepeatBoth : BarlineType.RepeatEnd,
        _ => Barlines.Where(b => b.Repeat is null && b.Style == style).Select(b => (BarlineType?)b.Type).FirstOrDefault()
             ?? BarlineType.Single
    };
}
