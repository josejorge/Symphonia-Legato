// File: PenTrayUiTests.cs
// Description: The pen tray's drawers and the card beside a clicked note, used with the mouse in the real window.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAssertions;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.Desktop.Controls;
using SymphoniaLegato.Desktop.Services;
using SymphoniaLegato.Desktop.ViewModels;
using Xunit;

namespace SymphoniaLegato.Desktop.Tests;

public sealed class PenTrayUiTests
{
    private static Note WriteAndSelect(UiHarness ui)
    {
        ui.ClickStaff(0, 1, 5);
        var note = ui.Treble.Measures[0].Notes.Single();
        ui.ClickNote(0, note);
        ui.Pump();
        return note;
    }

    [AvaloniaTheory]
    [InlineData(AppTheme.Dark)]
    [InlineData(AppTheme.Light)]
    [InlineData(AppTheme.HighContrast)]
    public void EveryDrawer_ShowsItsTiles_InsideTheWindow(AppTheme theme)
    {
        using var ui = new UiHarness();
        try
        {
            ((App)Application.Current!).SetTheme(theme);
            (ui.Window.Width, ui.Window.Height) = (900, 600);
            ui.Pump();
            foreach (var (name, count) in new[] { ("Expression", 20), ("Signs", 29), ("Repeats", 8) })
            {
                var tiles = ui.OpenDrawer(name);
                tiles.Should().HaveCount(count);
                foreach (var (tile, button) in tiles)
                {
                    var root = (TopLevel)button.GetVisualRoot()!;
                    new Rect(root.ClientSize).Contains(new Rect(button.TranslatePoint(default, root)!.Value, button.Bounds.Size))
                        .Should().BeTrue($"{tile} must be fully visible");
                }
                ui.Screenshot($"drawer-{theme}-{name}");
                if (tiles.First().Value.GetVisualRoot() is Window popup && popup != ui.Window) ui.Screenshot($"drawer-{theme}-{name}-popup", popup);
                ui.ByName<Button>($"{name} drawer").Flyout!.Hide();
                ui.Pump();
            }
        }
        finally { ((App)Application.Current!).SetTheme(AppTheme.Dark); }
    }

    [AvaloniaFact]
    public void DrawerTiles_WriteOnTheSheet_AndTheDrawerStaysOpen()
    {
        using var ui = new UiHarness();
        var note = WriteAndSelect(ui);
        var tiles = ui.OpenDrawer("Expression");
        ui.ClickTile(tiles["Trill"]);
        ui.ClickTile(tiles["ff"]);
        ui.ClickTile(tiles["Crescendo"]);
        ui.Treble.Measures[0].Notes.Single(n => n.Id == note.Id).Articulation.Should().Be(Articulation.Trill);
        ui.Treble.Measures[0].Dynamics.Should().ContainSingle().Which.Level.Should().Be(DynamicLevel.Ff);
        ui.Treble.Measures[0].Hairpins.Should().ContainSingle();
        ui.ByName<Button>("Expression drawer").Flyout!.IsOpen.Should().BeTrue();
    }

    [AvaloniaFact]
    public void EveryPicture_FitsItsTile()
    {
        using var ui = new UiHarness();
        const double size = 46, space = 5.5;
        var marks = ui.Editor.Marks;
        foreach (var item in marks.Expression.Concat(marks.Signs).Concat(marks.Repeats).SelectMany(g => g.Items))
        {
            var (sp, origin) = NotationTile.Place(item.Picture, space, new Size(size, size));
            var box = item.Picture.Bounds;
            var drawn = new Rect(origin + box.TopLeft * sp, box.Size * sp);
            new Rect(0, 0, size, size).Inflate(0.01).Contains(drawn).Should().BeTrue($"{item.Name} is drawn at {drawn}");
        }
    }

    /// <summary>Every tile's command must accept the parameter it is given.</summary>
    [AvaloniaFact]
    public void EveryTile_ChangesTheScore()
    {
        using var ui = new UiHarness();
        var groups = ui.Editor.Marks.Expression.Concat(ui.Editor.Marks.Signs).Concat(ui.Editor.Marks.Repeats);
        foreach (var item in groups.SelectMany(g => g.Items))
        {
            ui.Vm.NewScoreCommand.Execute(null);
            ui.Pump();
            WriteAndSelect(ui);
            // What a new score already has cannot be seen changing; start from something else.
            if (item.Name == "Treble clef") ui.Editor.SetClefCommand.Execute(ClefType.Bass);
            if (item.Name == "C major / A minor") ui.Editor.SetKeySignatureCommand.Execute("3");
            if (item.Name == "4/4") ui.Editor.SetTimeSignatureCommand.Execute("5/4");
            if (item.Name == "Normal bar line") ui.Editor.SetBarlineCommand.Execute(BarlineType.Double);
            var before = Picture(ui);
            item.Command.Execute(item.Parameter);
            ui.Pump();
            Picture(ui).Should().NotBe(before, $"{item.Name} was chosen");
        }
    }

    private static string Picture(UiHarness ui) => string.Join("|", ui.Treble.Measures.Select(m =>
        $"{m.StartBarline}{m.EndBarline}{m.Dynamics.Count}{m.Hairpins.Count}"
        + $"{string.Join(",", m.Notes.Select(n => n.Articulation))}")) + Headers(ui);

    private static string Headers(UiHarness ui) => string.Join(",", ui.Editor.LayoutResult!.Pages[0].Systems[0].Staves[0]
        .Measures.Select(m => $"{m.Ending?.Text}{m.ClefType}{m.KeySignature.Fifths}{m.TimeSignature}"));

    // ── Note card ─────────────────────────────────────────────────────

    private static Border Card(UiHarness ui) =>
        ui.Window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "NoteCard");

    [AvaloniaFact]
    public void ClickingANote_OpensItsCard_WhichChangesThatNote()
    {
        using var ui = new UiHarness();
        ui.ClickStaff(0, 1, 5);
        Card(ui).IsEffectivelyVisible.Should().BeFalse("writing a note must not put anything in the way of the next one");
        var note = ui.Treble.Measures[0].Notes.Single();
        ui.ClickNote(0, note);
        ui.Pump();
        Card(ui).IsEffectivelyVisible.Should().BeTrue();
        ui.Screenshot("note-card");

        ui.Click(ui.ByName<Button>("Sharp on this note"));
        ui.Treble.Measures[0].Notes.Single().Pitch!.Value.Accidental.Should().Be(Accidental.Sharp);
        var accent = ui.ByName<Button>("Accent on this note");
        ui.Click(accent);
        ui.Treble.Measures[0].Notes.Single().Articulation.Should().Be(Articulation.Accent);
        accent.Classes.Should().Contain("on");
        ui.Click(accent);
        ui.Treble.Measures[0].Notes.Single().Articulation.Should().Be(Articulation.None);

        ui.Click(ui.ByName<Button>("Delete this note"));
        ui.Treble.Measures[0].Notes.Should().BeEmpty();
        Card(ui).IsEffectivelyVisible.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData(0, 11)] // high on the top staff: no room above
    [InlineData(0, 1)]
    [InlineData(1, 3)]
    public void NoteCard_StaysInView_AndLeavesTheNoteFree(int staff, int position)
    {
        using var ui = new UiHarness();
        (ui.Window.Width, ui.Window.Height) = (900, 600);
        var scroller = ui.Canvas.FindAncestorOfType<ScrollViewer>()!;
        if (staff > 0) scroller.Offset = new Vector(0, 100); // the lower staff is out of view in a small window
        ui.Pump();
        ui.ClickStaff(staff, 1, position, 0.1);
        var note = ui.Score.Parts[0].Staves[staff].Measures[0].Notes.Single();
        ui.ClickNote(staff, note);
        ui.Pump();
        var card = Card(ui);
        card.IsEffectivelyVisible.Should().BeTrue();
        var box = new Rect(card.TranslatePoint(default, scroller)!.Value, card.Bounds.Size);
        ui.Screenshot($"note-card-{staff}-{position}");
        new Rect(scroller.Bounds.Size).Contains(box).Should().BeTrue($"card at {box}");
        var element = ui.Editor.LayoutResult!.Pages[0].Systems.SelectMany(s => s.Staves).SelectMany(s => s.Measures)
            .SelectMany(m => m.Elements).First(e => e.NoteId == note.Id);
        box.Contains(ui.Canvas.TranslatePoint(new Point(element.X, element.Y), scroller)!.Value).Should().BeFalse();
    }

    [AvaloniaFact]
    public void Escape_ClosesTheCard_AndMovingOnDoesToo()
    {
        using var ui = new UiHarness();
        var note = WriteAndSelect(ui);
        ui.Press(PhysicalKey.Escape);
        Card(ui).IsEffectivelyVisible.Should().BeFalse();
        ui.Editor.SelectedNoteId.Should().Be(note.Id, "only the card was closed");
        ui.ClickNote(0, note);
        ui.Pump();
        Card(ui).IsEffectivelyVisible.Should().BeTrue();
        ui.ClickStaff(0, 1, 6, 0.8);
        Card(ui).IsEffectivelyVisible.Should().BeFalse("another note was written");
    }

    [AvaloniaFact]
    public void ZoomButtons_InTheStatusBar_Work()
    {
        using var ui = new UiHarness();
        ui.Click(ui.ByName<Button>("Zoom in"));
        ui.Vm.Zoom.Should().BeGreaterThan(1);
        ui.Click(ui.ByName<Button>("Zoom out"));
        ui.Vm.Zoom.Should().BeApproximately(1, 0.001);
    }
}
