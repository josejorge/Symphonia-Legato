// File: TupletUiTests.cs
// Description: Enters, fills, removes and draws triplets through the real window.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using FluentAssertions;
using SymphoniaLegato.Core.Models;
using Xunit;

namespace SymphoniaLegato.Desktop.Tests;

public sealed class TupletUiTests
{
    private const RawInputModifiers Ctrl = RawInputModifiers.Control;

    private static string Show(Measure m) => string.Join(" ", m.Notes.Select(n =>
        $"{(n.IsRest ? "R" : n.Pitch!.Value.Name.ToString())}{(n.TupletGroup is null ? "" : "t")}{n.Duration.Value}"));

    [AvaloniaFact]
    public void TripletButton_TypedNotes_ThenBackToNormal()
    {
        using var ui = new UiHarness();
        ui.Press(PhysicalKey.Digit4); // eighth
        ui.Click(ui.ByName<Button>("Triplet"));
        ui.Editor.IsTriplet.Should().BeTrue();
        ui.Press(PhysicalKey.C);
        Show(ui.Treble.GetMeasure(1)!).Should().Be("CtEighth RtEighth RtEighth");
        ui.Screenshot("triplet-started");
        foreach (var key in new[] { PhysicalKey.D, PhysicalKey.E, PhysicalKey.F, PhysicalKey.G, PhysicalKey.A }) ui.Press(key);
        ui.Press(PhysicalKey.Digit3, Ctrl); // off again
        ui.Editor.IsTriplet.Should().BeFalse();
        ui.Press(PhysicalKey.B);
        Show(ui.Treble.GetMeasure(1)!).Should().Be("CtEighth DtEighth EtEighth FtEighth GtEighth AtEighth BEighth");

        for (int i = 0; i < 7; i++) ui.Press(PhysicalKey.Z, Ctrl);
        ui.Treble.GetMeasure(1)!.Notes.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void ClickingAboveATripletRest_FillsIt()
    {
        using var ui = new UiHarness();
        ui.Press(PhysicalKey.Digit4);
        ui.Press(PhysicalKey.Digit3, Ctrl);
        ui.Press(PhysicalKey.C);
        var bar = ui.Treble.GetMeasure(1)!;
        var rest = bar.Notes[2];
        var measure = ui.Editor.LayoutResult!.Pages[0].Systems[0].Staves[0].Measures[0];
        double x = measure.Elements.Single(e => e.NoteId == rest.Id).X;
        ui.ClickStaff(0, 1, 9, (x - measure.NotesStartX) / (measure.NotesEndX - measure.NotesStartX));
        Show(bar).Should().Be("CtEighth RtEighth FtEighth");
    }

    [AvaloniaFact]
    public void SelectionMode_MakesAndRemovesTriplets_AndDeleteLeavesARest()
    {
        using var ui = new UiHarness();
        ui.Press(PhysicalKey.C);
        ui.Press(PhysicalKey.N);
        ui.Press(PhysicalKey.Digit3, Ctrl);
        var bar = ui.Treble.GetMeasure(1)!;
        Show(bar).Should().Be("CtEighth RtEighth RtEighth");
        ui.Editor.IsTriplet.Should().BeTrue("the palette shows what the selected note belongs to");
        ui.Editor.SelectedDuration.Should().Be(Duration.Eighth);
        ui.Click(ui.ByName<Button>("Triplet"));
        Show(bar).Should().Be("CQuarter");
        ui.Editor.IsTriplet.Should().BeFalse();

        ui.Press(PhysicalKey.Digit3, Ctrl);
        ui.Press(PhysicalKey.N);
        ui.Press(PhysicalKey.Digit4);
        ui.Press(PhysicalKey.D);
        ui.Press(PhysicalKey.E);
        ui.Press(PhysicalKey.ArrowLeft);
        ui.Press(PhysicalKey.Delete);
        Show(bar).Should().Be("CtEighth RtEighth EtEighth");
        ui.Press(PhysicalKey.G); // typing goes on where the note was deleted
        Show(bar).Should().Be("CtEighth GtEighth EtEighth");
    }

    /// <summary>Not a check of taste: draws many cases into one picture to look at.</summary>
    [AvaloniaFact]
    public void AllKindsOfTuplets_AreDrawn()
    {
        using var ui = new UiHarness();
        void Enter(string keys, PhysicalKey length, PhysicalKey? tuplet)
        {
            ui.Press(length);
            if (tuplet is { } t) ui.Press(t, Ctrl);
            foreach (char c in keys) ui.Press(Enum.Parse<PhysicalKey>(c.ToString()));
            if (tuplet is { } off) ui.Press(off, Ctrl);
        }
        Enter("CDEGAB", PhysicalKey.Digit4, PhysicalKey.Digit3);
        Enter("CDE", PhysicalKey.Digit3, PhysicalKey.Digit3);
        Enter("CDEFG", PhysicalKey.Digit5, PhysicalKey.Digit5);
        Enter("AGFEDC", PhysicalKey.Digit5, PhysicalKey.Digit6);
        Enter("CEGCEGC", PhysicalKey.Digit5, PhysicalKey.Digit7);
        Enter("C", PhysicalKey.Digit4, PhysicalKey.Digit3);
        ui.Press(PhysicalKey.ArrowDown, RawInputModifiers.Alt);
        Enter("CDEFGA", PhysicalKey.Digit4, PhysicalKey.Digit3);
        Enter("CDE", PhysicalKey.Digit3, PhysicalKey.Digit3);
        ui.Treble.Measures.Concat(ui.Bass.Measures).Should().OnlyContain(m => m.UsedTicks == 0 || m.UsedTicks == 4096);
        ui.Editor.LayoutResult!.Pages[0].Systems.SelectMany(s => s.Staves).SelectMany(s => s.Measures)
            .SelectMany(m => m.Tuplets).Select(t => t.Number).Should().Contain([3, 5, 6, 7]);
        ui.Screenshot("tuplets");
    }
}
