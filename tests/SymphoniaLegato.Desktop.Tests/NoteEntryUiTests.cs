// File: NoteEntryUiTests.cs
// Description: End-to-end note entry, toolbar, shortcut and navigation tests against the real main window.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using FluentAssertions;
using SymphoniaLegato.Core.Models;
using Xunit;

namespace SymphoniaLegato.Desktop.Tests;

public sealed class NoteEntryUiTests
{
    // ── Mouse entry ───────────────────────────────────────────────────

    [AvaloniaFact]
    public void ClickingStaffLines_EntersThosePitches()
    {
        using var ui = new UiHarness();
        ui.ClickStaff(0, 1, 1, 0.1);   // bottom line, E4
        ui.ClickStaff(0, 1, 9, 0.9);   // top line, F5
        ui.Names(ui.Treble).Should().Be("E4 F5");
        ui.Screenshot("entry");
    }

    [AvaloniaTheory]
    [InlineData(0, -1, "C4")]  // middle C, one ledger line below treble
    [InlineData(0, 11, "A5")]  // one ledger line above treble
    [InlineData(1, 11, "C4")]  // middle C, one ledger line above bass
    [InlineData(1, -1, "E2")]  // one ledger line below bass
    public void ClickingLedgerPositions_EntersNotesOutsideTheStaff(int staff, int pos, string expected)
    {
        using var ui = new UiHarness();
        ui.ClickStaff(staff, 1, pos);
        ui.Names(ui.Score.Parts[0].Staves[staff]).Should().Be(expected);
    }

    [AvaloniaFact]
    public void ClickingBetweenTwoNotes_InsertsBetweenThem()
    {
        using var ui = new UiHarness();
        ui.ClickStaff(0, 1, 1, 0.05);
        ui.ClickStaff(0, 1, 5, 0.9);
        ui.Names(ui.Treble).Should().Be("E4 B4");
        // Halfway between the two noteheads, wherever the spacing put them.
        var staff = ui.Editor.LayoutResult!.Pages[0].Systems[0].Staves[0];
        var notes = staff.Measures[0].Elements;
        ui.ClickAt(Avalonia.VisualExtensions.TranslatePoint(ui.Canvas,
            new Avalonia.Point((notes[0].X + notes[1].X) / 2, staff.Y + 6 * staff.Height / 8), ui.Window)!.Value);
        ui.Names(ui.Treble).Should().Be("E4 G4 B4");
    }

    [AvaloniaFact]
    public void ClickingAboveAnExistingNote_BuildsAChord()
    {
        using var ui = new UiHarness();
        ui.ClickStaff(0, 1, 1, 0.05);
        var el = ui.Editor.LayoutResult!.Pages[0].Systems[0].Staves[0].Measures[0].Elements[0];
        var staff = ui.Editor.LayoutResult!.Pages[0].Systems[0].Staves[0];
        var pt = Avalonia.VisualExtensions.TranslatePoint(ui.Canvas,
            new Avalonia.Point(el.X, staff.Y + 4 * staff.Height / 8), ui.Window)!.Value;
        ui.ClickAt(pt);                // B4 straight above E4
        ui.Treble.Measures[0].Notes.Should().ContainSingle()
            .Which.ChordNotes.Should().Equal(new Pitch(NoteName.B, Accidental.Natural, 4));
    }

    [AvaloniaFact]
    public void ClickingANote_SelectsItAndDoesNotAddAnother()
    {
        using var ui = new UiHarness();
        ui.ClickStaff(0, 1, 1, 0.1);
        ui.ClickStaff(0, 1, 5, 0.9);
        var first = ui.Treble.Measures[0].Notes[0];
        ui.ClickNote(0, first);
        ui.Editor.SelectedNoteId.Should().Be(first.Id);
        ui.Canvas.SelectedNoteId.Should().Be(first.Id);
        ui.Treble.Measures[0].Notes.Should().HaveCount(2);
    }

    [AvaloniaFact]
    public void SelectionHighlight_KeepsFollowingAfterAClick()
    {
        // The canvas must not overwrite its own SelectedNoteId binding.
        using var ui = new UiHarness();
        ui.ClickStaff(0, 1, 1, 0.1);
        ui.ClickNote(0, ui.Treble.Measures[0].Notes[0]);
        ui.Press(PhysicalKey.G);
        ui.Canvas.SelectedNoteId.Should().Be(ui.Treble.Measures[0].Notes[1].Id);
    }

    [AvaloniaFact]
    public void FillingAMeasure_FlowsIntoTheNext()
    {
        using var ui = new UiHarness();
        for (int i = 0; i < 5; i++) ui.ClickStaff(0, 1, 3, 0.98);
        ui.Treble.GetMeasure(1)!.Notes.Should().HaveCount(4);
        ui.Treble.GetMeasure(2)!.Notes.Should().HaveCount(1);
    }

    // ── Toolbar ───────────────────────────────────────────────────────

    [AvaloniaFact]
    public void RestToggle_EntersRests()
    {
        using var ui = new UiHarness();
        ui.Click(ui.ByName<ToggleButton>("Toggle rest"));
        ui.Editor.InputRest.Should().BeTrue();
        ui.ClickStaff(0, 1, 5);
        ui.Names(ui.Treble).Should().Be("R");
    }

    [AvaloniaFact]
    public void DotToggle_EntersDottedNotes()
    {
        using var ui = new UiHarness();
        ui.Click(ui.ByName<ToggleButton>("Toggle dotted"));
        ui.ClickStaff(0, 1, 5);
        ui.Treble.Measures[0].Notes.Single().Duration.Should().Be(Duration.DottedQuarter);
    }

    [AvaloniaFact]
    public void EntryModeToggle_SwitchesToSelectionMode()
    {
        using var ui = new UiHarness();
        ui.Click(ui.ByName<ToggleButton>("Toggle note entry mode"));
        ui.Editor.InputMode.Should().BeFalse();
        ui.ClickStaff(0, 1, 5);
        ui.Treble.Measures[0].Notes.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void PanelToggles_OpenTheirPanels()
    {
        using var ui = new UiHarness();
        ui.Click(ui.ByName<ToggleButton>("Toggle metronome"));
        ui.Vm.ShowMetronome.Should().BeTrue();
        ui.Click(ui.ByName<ToggleButton>("Toggle AI assistant"));
        ui.Vm.ShowAIAssistant.Should().BeTrue();
    }

    [AvaloniaFact]
    public void DurationButtons_AndNumberKeys_StayInSync()
    {
        using var ui = new UiHarness();
        var half = ui.ByTip<RadioButton>("Half");
        var eighth = ui.ByTip<RadioButton>("Eighth");
        ui.Click(half);
        ui.Editor.SelectedDuration.Should().Be(Duration.Half);
        ui.Press(PhysicalKey.Digit4);
        ui.Editor.SelectedDuration.Should().Be(Duration.Eighth);
        eighth.IsChecked.Should().BeTrue();
        half.IsChecked.Should().BeFalse();
    }

    [AvaloniaFact]
    public void SpaceAfterClickingAToolbarButton_StillPlays()
    {
        using var ui = new UiHarness();
        ui.Press(PhysicalKey.C);
        ui.Click(ui.ByName<ToggleButton>("Toggle rest"));
        ui.Press(PhysicalKey.Space);
        ui.Vm.PlaybackVm!.IsPlaying.Should().BeTrue();
    }

    // ── Keyboard shortcuts ────────────────────────────────────────────

    [AvaloniaFact]
    public void CtrlZ_AndCtrlY_UndoAndRedo()
    {
        using var ui = new UiHarness();
        ui.Press(PhysicalKey.C);
        ui.Press(PhysicalKey.Z, RawInputModifiers.Control);
        ui.Names(ui.Treble).Should().BeEmpty();
        ui.Press(PhysicalKey.Y, RawInputModifiers.Control);
        ui.Names(ui.Treble).Should().Be("C4");
    }

    [AvaloniaFact]
    public void CtrlShortcuts_ReachTheirCommands()
    {
        using var ui = new UiHarness();
        int saveAs = 0, open = 0;
        ui.Vm.PickSavePath = _ => { saveAs++; return Task.FromResult<string?>(null); };
        ui.Vm.PickOpenPath = () => { open++; return Task.FromResult<string?>(null); };
        ui.Press(PhysicalKey.S, RawInputModifiers.Control);
        ui.Press(PhysicalKey.S, RawInputModifiers.Control | RawInputModifiers.Shift);
        ui.Press(PhysicalKey.O, RawInputModifiers.Control);
        saveAs.Should().Be(2);
        open.Should().Be(1);
        double z = ui.Editor.Zoom;
        ui.Press(PhysicalKey.Equal, RawInputModifiers.Control);
        ui.Editor.Zoom.Should().BeGreaterThan(z);
        ui.Press(PhysicalKey.Digit0, RawInputModifiers.Control);
        ui.Editor.Zoom.Should().Be(1.0);
        ui.Press(PhysicalKey.M, RawInputModifiers.Control | RawInputModifiers.Shift);
        ui.Vm.ShowMetronome.Should().BeTrue();
    }

    [AvaloniaFact]
    public void ArrowKeys_MoveTheSelection_AcrossMeasures()
    {
        using var ui = new UiHarness();
        foreach (var k in new[] { PhysicalKey.C, PhysicalKey.D, PhysicalKey.E, PhysicalKey.F, PhysicalKey.G })
            ui.Press(k);
        var all = ui.Treble.Measures.SelectMany(m => m.Notes).ToList();
        ui.Editor.SelectedNoteId.Should().Be(all[4].Id);
        ui.Press(PhysicalKey.ArrowLeft);
        ui.Editor.SelectedNoteId.Should().Be(all[3].Id);
        ui.Editor.SelectedMeasure.Should().Be(1);
        ui.Press(PhysicalKey.ArrowRight);
        ui.Editor.SelectedNoteId.Should().Be(all[4].Id);
        ui.Editor.SelectedMeasure.Should().Be(2);
    }

    [AvaloniaFact]
    public void UpDownKeys_ChangeTheSelectedPitch()
    {
        using var ui = new UiHarness();
        ui.Press(PhysicalKey.C);
        ui.Press(PhysicalKey.ArrowUp);
        ui.Names(ui.Treble).Should().Be("D4");
        ui.Press(PhysicalKey.ArrowDown, RawInputModifiers.Control);
        ui.Names(ui.Treble).Should().Be("D3");
        ui.Press(PhysicalKey.Z, RawInputModifiers.Control);
        ui.Names(ui.Treble).Should().Be("D4");
    }

    [AvaloniaFact]
    public void DeleteThenType_ContinuesWhereTheNoteWas()
    {
        using var ui = new UiHarness();
        foreach (var k in new[] { PhysicalKey.C, PhysicalKey.D, PhysicalKey.E }) ui.Press(k);
        ui.Press(PhysicalKey.ArrowLeft);           // on D
        ui.Press(PhysicalKey.Delete);
        ui.Names(ui.Treble).Should().Be("C4 E4");
        ui.Treble.Measures[0].Notes.Select(n => n.TickOffset).Should().Equal(0, 1024);
        ui.Press(PhysicalKey.F);
        ui.Names(ui.Treble).Should().Be("C4 F4 E4");
        ui.Treble.Measures[0].Notes.Select(n => n.TickOffset).Should().OnlyHaveUniqueItems();
    }

    [AvaloniaFact]
    public void BassStaffClick_ThenTyping_StaysOnTheBassStaff()
    {
        using var ui = new UiHarness();
        ui.ClickStaff(1, 1, 5);
        ui.Press(PhysicalKey.E);
        ui.Names(ui.Bass).Should().Be("D3 E3");
        ui.Names(ui.Treble).Should().BeEmpty();
    }

    [AvaloniaFact]
    public void NewScore_ResetsTheEntryPoint()
    {
        using var ui = new UiHarness();
        for (int i = 0; i < 9; i++) ui.Press(PhysicalKey.C);
        ui.Vm.NewScoreCommand.Execute(null);
        ui.Pump();
        ui.Press(PhysicalKey.G);
        ui.Treble.GetMeasure(1)!.Notes.Should().ContainSingle();
    }

    // ── Playback cursor / painting ────────────────────────────────────

    [AvaloniaFact]
    public void PlaybackCursor_OnALongScore_AutoScrollsWithoutCrashing()
    {
        using var ui = new UiHarness();
        ui.Editor.Editor!.AddMeasures(4, 60);
        ui.Pump();
        ui.Editor.PlaybackTick = 40 * 4096;
        ui.Pump();
        ui.Pump();
        var scroller = Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ScrollViewer>(ui.Canvas)!;
        scroller.Offset.Y.Should().BeGreaterThan(0);
    }

    [AvaloniaFact]
    public void MenuItems_AllDoSomething()
    {
        // A leaf menu item with no command is a promise the app does not keep.
        using var ui = new UiHarness();
        var dead = new List<string>();
        void Walk(IEnumerable<object?> items)
        {
            foreach (var mi in items.OfType<MenuItem>())
            {
                if (mi.ItemsSource is not null) continue;
                if (mi.Items.Count > 0) Walk(mi.Items);
                else if (mi.Command is null) dead.Add(mi.Header?.ToString() ?? "?");
            }
        }
        var menu = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(ui.Window).OfType<Menu>().First();
        Walk(menu.Items);
        dead.Should().BeEmpty();
    }
}
