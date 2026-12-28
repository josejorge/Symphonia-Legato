// File: RepeatsUiTests.cs
// Description: Drives the real window to add repeat signs, endings and bar lines, and checks playback follows them.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAssertions;
using SymphoniaLegato.Core.Models;
using Xunit;

namespace SymphoniaLegato.Desktop.Tests;

public sealed class RepeatsUiTests
{
    private const RawInputModifiers Ctrl = RawInputModifiers.Control;

    private static void GoTo(UiHarness ui, int measure)
    {
        ui.Editor.SelectedMeasure = measure;
        ui.Pump();
    }

    [AvaloniaFact]
    public void RepeatButtons_ActOnBothHands_AndUndo()
    {
        using var ui = new UiHarness();
        GoTo(ui, 2);
        ui.Click(ui.ByName<Button>("Start repeat"));
        GoTo(ui, 3);
        ui.Click(ui.ByName<Button>("First ending"));
        GoTo(ui, 4);
        ui.Click(ui.ByName<Button>("Second ending"));

        foreach (var staff in new[] { ui.Treble, ui.Bass })
        {
            staff.GetMeasure(2)!.StartBarline.Should().Be(BarlineType.RepeatStart);
            staff.GetMeasure(3)!.Endings.Should().Equal(1);
            staff.GetMeasure(3)!.EndBarline.Should().Be(BarlineType.RepeatEnd, "a first ending brings its repeat sign");
            staff.GetMeasure(4)!.Endings.Should().Equal(2);
        }
        string.Join(" ", PlaybackOrder.Of(ui.Score).Steps.Take(6).Select(s => s.MeasureNumber)).Should().Be("1 2 3 2 4");
        ui.Screenshot("repeats");

        ui.Click(ui.ByName<Button>("Second ending")); // pressing again takes it away
        ui.Treble.GetMeasure(4)!.Endings.Should().BeEmpty();
        for (int i = 0; i < 4; i++) ui.Press(PhysicalKey.Z, Ctrl);
        ui.Treble.Measures.Should().OnlyContain(m => m.Endings.Count == 0 && m.StartBarline == BarlineType.Single);
        ui.Bass.GetMeasure(3)!.EndBarline.Should().Be(BarlineType.Single);
    }

    [AvaloniaFact]
    public void AllSymbols_AreDrawn()
    {
        using var ui = new UiHarness();
        ui.Editor.AddLineCommand.Execute(null);
        ui.Editor.SetKeySignatureCommand.Execute("3");
        Note N(NoteName name, int octave, NoteValue value, int dots = 0, Accidental acc = Accidental.Natural, Articulation art = Articulation.None) =>
            new() { Pitch = new Pitch(name, acc, octave), Duration = new Duration(value, dots), Articulation = art, ShowAccidental = acc != Accidental.Natural };
        Note R(NoteValue value) => new() { Duration = new Duration(value, 0) };
        void Fill(Staff staff, int measure, params Note[] notes) { foreach (var n in notes) staff.GetMeasure(measure)!.AddNote(n); }

        Fill(ui.Treble, 1, N(NoteName.C, 4, NoteValue.Quarter, 1, art: Articulation.Staccato), N(NoteName.G, 5, NoteValue.Eighth),
            N(NoteName.B, 4, NoteValue.Half, 0, Accidental.Flat, Articulation.Fermata));
        Fill(ui.Treble, 2, N(NoteName.F, 4, NoteValue.Quarter, art: Articulation.Accent), N(NoteName.E, 5, NoteValue.Sixteenth), R(NoteValue.Sixteenth), R(NoteValue.Eighth),
            N(NoteName.A, 5, NoteValue.Quarter, 0, Accidental.DoubleSharp, Articulation.Tenuto), R(NoteValue.Quarter));
        Fill(ui.Treble, 3, N(NoteName.D, 5, NoteValue.Whole, art: Articulation.Trill));
        Fill(ui.Treble, 4, N(NoteName.E, 4, NoteValue.ThirtySecond), R(NoteValue.ThirtySecond), R(NoteValue.Sixteenth), R(NoteValue.Eighth),
            N(NoteName.C, 5, NoteValue.Quarter, 0, Accidental.DoubleFlat, Articulation.Marcato), R(NoteValue.Half));
        Fill(ui.Bass, 1, R(NoteValue.Whole));
        Fill(ui.Bass, 2, N(NoteName.A, 2, NoteValue.Half, 1), N(NoteName.E, 2, NoteValue.Quarter));
        ui.Treble.GetMeasure(1)!.Dynamics.Add(new Dynamic { Level = DynamicLevel.Mf });
        ui.Treble.GetMeasure(2)!.Dynamics.Add(new Dynamic { Level = DynamicLevel.Sfz });
        foreach (var staff in new[] { ui.Treble, ui.Bass })
        {
            staff.GetMeasure(1)!.StartBarline = BarlineType.RepeatStart;
            staff.GetMeasure(2)!.EndBarline = BarlineType.RepeatEnd;
            staff.GetMeasure(3)!.StartBarline = BarlineType.RepeatStart;
            staff.GetMeasure(3)!.EndBarline = BarlineType.Dashed;
            staff.GetMeasure(4)!.EndBarline = BarlineType.RepeatEnd;
            staff.GetMeasure(5)!.EndBarline = BarlineType.Double;
        }
        ui.Editor.Zoom = 1.75; // also lays the edited score out again
        ui.Pump();
        ui.Canvas.FindAncestorOfType<ScrollViewer>()!.Offset = default; // back to the top of the page
        ui.Screenshot("symbols");

        var symbols = ui.Editor.LayoutResult!.Pages[0].Systems[0].Staves[0].Measures
            .SelectMany(m => Core.Interfaces.Engraving.Symbols(m, 0, 10, Rendering.LelandGlyphs.Instance)).ToList();
        symbols.Count(s => s.Role == Core.Interfaces.SymbolRole.Notehead).Should().BeGreaterThan(5);
        symbols.Should().OnlyContain(s => double.IsFinite(s.X) && double.IsFinite(s.Y));
    }

    [AvaloniaFact]
    public void PlaybackCursor_GoesBackAtARepeat()
    {
        using var ui = new UiHarness();
        ui.Press(PhysicalKey.C);
        GoTo(ui, 1);
        ui.Click(ui.ByName<Button>("End repeat"));
        double measureSeconds = 4 * 60.0 / ui.Score.InitialTempo;

        ui.Engine.RaisePosition(TimeSpan.FromSeconds(measureSeconds * 1.5)); // the second time through measure 1
        ui.Pump();

        ui.Editor.PlaybackTick.Should().BeApproximately(2048, 2);
        ui.Screenshot("repeat-cursor");
    }
}
