// File: MarksViewModel.cs
// Description: What the pen tray's drawers offer: expression, clefs and signatures, repeats and bar lines, each with a picture and a command.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using System.Windows.Input;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.Desktop.Controls;

namespace SymphoniaLegato.Desktop.ViewModels;

/// <summary>One thing that can be put on the sheet. The caption is for pictures that need reading, like keys.</summary>
public sealed record MarkItem(string Name, string Tip, ICommand Command, object Parameter, TilePicture Picture, string Caption = "");

/// <summary>A titled set of marks. The note says what they act on.</summary>
public sealed record MarkGroup(string Title, string Note, IReadOnlyList<MarkItem> Items);

/// <summary>The contents of the three drawers.</summary>
public sealed class MarksViewModel
{
    public IReadOnlyList<MarkGroup> Expression { get; }
    public IReadOnlyList<MarkGroup> Signs { get; }
    public IReadOnlyList<MarkGroup> Repeats { get; }

    private const string FromHere = "from the current measure on", OnMeasures = "on the current or selected measures",
        OnNote = "on the selected note";

    public MarksViewModel(ScoreEditorViewModel editor)
    {
        MarkItem Mark(string name, Articulation mark, MusicSymbol symbol, string meaning) =>
            new(name, $"{name}: {meaning}. Again to remove", editor.SetArticulationCommand, mark, TilePictures.Mark(symbol));
        MarkItem Dynamic(DynamicLevel level, string name) =>
            new(new Dynamic { Level = level }.Symbol, name, editor.AddDynamicCommand, level, TilePictures.Dynamic(level));
        MarkItem Hairpin(HairpinType type, string name, string meaning) =>
            new(name, $"{name}: {meaning}, to the end of the measure", editor.AddHairpinCommand, type, TilePictures.Hairpin(type));
        MarkItem Clef(ClefType type) => new($"{type} clef", $"{type} clef", editor.SetClefCommand, type, TilePictures.Clef(type));
        MarkItem Key(int fifths, string name) => new(name, name, editor.SetKeySignatureCommand, $"{fifths}", TilePictures.Key(fifths),
            Caption: name[..name.IndexOf(' ')]);
        MarkItem Time(int beats, int unit) =>
            new($"{beats}/{unit}", $"{beats}/{unit} time", editor.SetTimeSignatureCommand, $"{beats}/{unit}", TilePictures.Time(beats, unit));
        MarkItem Bar(BarlineType type, string name) => new(name, name, editor.SetBarlineCommand, type, TilePictures.Bar(type));

        Expression =
        [
            new("Touch", OnNote,
            [
                Mark("Staccato", Articulation.Staccato, MusicSymbol.StaccatoAbove, "short and detached"),
                Mark("Staccatissimo", Articulation.Staccatissimo, MusicSymbol.StaccatissimoAbove, "very short"),
                Mark("Tenuto", Articulation.Tenuto, MusicSymbol.TenutoAbove, "held for its full length"),
                Mark("Accent", Articulation.Accent, MusicSymbol.AccentAbove, "stressed"),
                Mark("Marcato", Articulation.Marcato, MusicSymbol.MarcatoAbove, "strongly stressed"),
                Mark("Fermata", Articulation.Fermata, MusicSymbol.FermataAbove, "held longer than written"),
                Mark("Trill", Articulation.Trill, MusicSymbol.Trill, "quickly alternating with the note above"),
                Mark("Mordent", Articulation.Mordent, MusicSymbol.Mordent, "one quick turn to the neighbouring note"),
                Mark("Turn", Articulation.Turn, MusicSymbol.Turn, "around the note, above and below")
            ]),
            new("Loudness", "from the selected note on",
            [
                Dynamic(DynamicLevel.Ppp, "Pianississimo: as soft as possible"), Dynamic(DynamicLevel.Pp, "Pianissimo: very soft"),
                Dynamic(DynamicLevel.P, "Piano: soft"), Dynamic(DynamicLevel.Mp, "Mezzo piano: rather soft"),
                Dynamic(DynamicLevel.Mf, "Mezzo forte: rather loud"), Dynamic(DynamicLevel.F, "Forte: loud"),
                Dynamic(DynamicLevel.Ff, "Fortissimo: very loud"), Dynamic(DynamicLevel.Fff, "Fortississimo: as loud as possible"),
                Dynamic(DynamicLevel.Sfz, "Sforzando: a sudden accent"),
                Hairpin(HairpinType.Crescendo, "Crescendo", "growing louder"),
                Hairpin(HairpinType.Decrescendo, "Diminuendo", "growing softer")
            ])
        ];
        Signs =
        [
            new("Clef", FromHere, [Clef(ClefType.Treble), Clef(ClefType.Bass), Clef(ClefType.Alto), Clef(ClefType.Tenor)]),
            new("Key", FromHere,
            [
                Key(0, "C major / A minor"), Key(1, "G major / E minor"), Key(2, "D major / B minor"), Key(3, "A major / F♯ minor"),
                Key(4, "E major / C♯ minor"), Key(5, "B major / G♯ minor"), Key(6, "F♯ major / D♯ minor"), Key(7, "C♯ major / A♯ minor"),
                Key(-1, "F major / D minor"), Key(-2, "B♭ major / G minor"), Key(-3, "E♭ major / C minor"), Key(-4, "A♭ major / F minor"),
                Key(-5, "D♭ major / B♭ minor"), Key(-6, "G♭ major / E♭ minor"), Key(-7, "C♭ major / A♭ minor")
            ]),
            new("Time", FromHere,
            [
                Time(2, 4), Time(3, 4), Time(4, 4), Time(5, 4), Time(2, 2),
                Time(3, 8), Time(6, 8), Time(7, 8), Time(9, 8), Time(12, 8)
            ])
        ];
        Repeats =
        [
            new("Repeats", OnMeasures,
            [
                new("Start repeat", "Start of a repeated section. Again to remove", editor.ToggleRepeatStartCommand, "", TilePictures.Bar(BarlineType.RepeatStart)),
                new("End repeat", "End of a repeated section: go back and play it again. Again to remove", editor.ToggleRepeatEndCommand, "", TilePictures.Bar(BarlineType.RepeatEnd)),
                new("First ending", "Played only the first time", editor.ToggleEndingCommand, "1", TilePictures.Ending(1)),
                new("Second ending", "Played only the second time", editor.ToggleEndingCommand, "2", TilePictures.Ending(2))
            ]),
            new("Bar line", "after the current measure",
            [
                Bar(BarlineType.Single, "Normal bar line"), Bar(BarlineType.Double, "Double bar line"),
                Bar(BarlineType.Final, "Final bar line"), Bar(BarlineType.Dashed, "Dashed bar line")
            ])
        ];
    }
}
