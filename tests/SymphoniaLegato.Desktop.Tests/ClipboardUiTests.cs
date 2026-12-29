// File: ClipboardUiTests.cs
// Description: Drives the real window to select several notes, cut, copy and paste them, and change note lengths.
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

public sealed class ClipboardUiTests
{
    private const RawInputModifiers Ctrl = RawInputModifiers.Control, Shift = RawInputModifiers.Shift;

    /// <summary>A window with C D E F typed into measure 1.</summary>
    private static UiHarness WithNotes()
    {
        var ui = new UiHarness();
        foreach (var key in new[] { PhysicalKey.C, PhysicalKey.D, PhysicalKey.E, PhysicalKey.F }) ui.Press(key);
        ui.Names(ui.Treble).Should().Be("C4 D4 E4 F4");
        return ui;
    }

    private static List<Note> Notes(UiHarness ui, int measure) => ui.Treble.GetMeasure(measure)!.Notes;

    private static void ShiftClick(UiHarness ui, Note note)
    {
        var el = ui.Editor.LayoutResult!.Pages[0].Systems.SelectMany(s => s.Staves)
            .SelectMany(s => s.Measures).SelectMany(m => m.Elements).First(e => e.NoteId == note.Id);
        ui.ClickAt(Avalonia.VisualExtensions.TranslatePoint(ui.Canvas, new Avalonia.Point(el.X, el.Y), ui.Window)!.Value, Shift);
    }

    [AvaloniaFact]
    public void ShiftClick_CopyAndPaste_WithTheToolbarButtons()
    {
        using var ui = WithNotes();
        ui.ClickNote(0, Notes(ui, 1)[0]);
        ShiftClick(ui, Notes(ui, 1)[2]);
        ui.Editor.SelectedNoteIds.Should().HaveCount(3);
        ui.Screenshot("range-selected");

        ui.Click(ui.ByName<Button>("Copy"));
        ui.Press(PhysicalKey.ArrowRight, Ctrl); // to the empty measure 2
        ui.Click(ui.ByName<Button>("Paste"));
        UiHarness.Names(Notes(ui, 2)).Should().Be("C4 D4 E4");
        ui.Editor.SelectedNoteIds.Should().BeEquivalentTo(Notes(ui, 2).Select(n => n.Id));
        ui.Screenshot("range-pasted");

        ui.Press(PhysicalKey.V, Ctrl); // again: carries on after what was just pasted
        UiHarness.Names(Notes(ui, 2)).Should().Be("C4 D4 E4 C4");
        UiHarness.Names(Notes(ui, 3)).Should().Be("D4 E4");
        ui.Press(PhysicalKey.Z, Ctrl);
        ui.Press(PhysicalKey.Z, Ctrl);
        ui.Names(ui.Treble).Should().Be("C4 D4 E4 F4");
    }

    [AvaloniaFact]
    public void Keyboard_SelectCutAndPaste()
    {
        using var ui = WithNotes();
        ui.Press(PhysicalKey.ArrowLeft, Shift); // F and E
        ui.Press(PhysicalKey.X, Ctrl);
        ui.Names(ui.Treble).Should().Be("C4 D4");
        ui.Press(PhysicalKey.Home);
        ui.Press(PhysicalKey.V, Ctrl);
        ui.Names(ui.Treble).Should().Be("E4 F4", "pasting replaces from the selected note on");
        ui.Vm.StatusMessage.Should().Contain("replacing 2");
    }

    [AvaloniaFact]
    public void PasteIntoTheOtherStaff()
    {
        using var ui = WithNotes();
        ui.Press(PhysicalKey.A, Ctrl);
        ui.Press(PhysicalKey.C, Ctrl);
        ui.Press(PhysicalKey.ArrowDown, RawInputModifiers.Alt);
        ui.Press(PhysicalKey.V, Ctrl);
        ui.Names(ui.Bass).Should().Be("C4 D4 E4 F4");
        ui.Names(ui.Treble).Should().Be("C4 D4 E4 F4");
    }

    [AvaloniaFact]
    public void ShiftClickOnTheStaff_NeverWritesANote()
    {
        using var ui = WithNotes();
        ui.ClickNote(0, Notes(ui, 1)[0]);
        ui.ClickAt(ui.StaffPoint(0, 1, 9, 0.99), Shift);
        ui.Names(ui.Treble).Should().Be("C4 D4 E4 F4");
        ui.Editor.SelectedNoteIds.Should().HaveCount(4);
    }

    [AvaloniaFact]
    public void ArrowsAndDelete_ActOnTheWholeSelection_InOneUndoStep()
    {
        using var ui = WithNotes();
        ui.Press(PhysicalKey.A, Ctrl);
        ui.Press(PhysicalKey.ArrowUp);
        ui.Names(ui.Treble).Should().Be("D4 E4 F4 G4");
        ui.Editor.SelectedNoteIds.Should().HaveCount(4, "the selection survives the change");
        ui.Press(PhysicalKey.Z, Ctrl);
        ui.Names(ui.Treble).Should().Be("C4 D4 E4 F4");
        ui.Press(PhysicalKey.A, Ctrl);
        ui.Press(PhysicalKey.Delete);
        ui.Names(ui.Treble).Should().BeEmpty();
    }

    [AvaloniaFact]
    public void QAndW_ChangeTheSelectedNote_WhileEnteringNotes()
    {
        using var ui = WithNotes();
        ui.ClickNote(0, Notes(ui, 1)[0]);
        ui.Press(PhysicalKey.Q);
        ui.Names(ui.Treble).Should().Be("C4 R D4 E4 F4");
        Notes(ui, 1)[0].Duration.Should().Be(Duration.Eighth);
        ui.Press(PhysicalKey.W);
        ui.Press(PhysicalKey.W);
        Notes(ui, 1)[0].Duration.Should().Be(Duration.Half);
        ui.Names(ui.Treble).Should().Be("C4 E4 F4");
        ui.Screenshot("length-changed");
    }

    [AvaloniaFact]
    public void SelectionMode_PaletteShowsAndChangesTheSelectedLength()
    {
        using var ui = WithNotes();
        ui.Press(PhysicalKey.N);
        ui.ClickNote(0, Notes(ui, 1)[0]);
        ui.Click(ui.ByName<RadioButton>("Eighth note"));
        Notes(ui, 1)[0].Duration.Should().Be(Duration.Eighth);
        ui.Click(ui.ByName<ToggleButton>("Toggle dotted"));
        Notes(ui, 1)[0].Duration.Should().Be(Duration.DottedEighth);

        ui.ClickNote(0, Notes(ui, 1)[^1]); // a plain quarter: the palette follows, the note stays
        ui.ByName<RadioButton>("Quarter note").IsChecked.Should().BeTrue();
        ui.ByName<ToggleButton>("Toggle dotted").IsChecked.Should().BeFalse();
        Notes(ui, 1)[^1].Duration.Should().Be(Duration.Quarter);

        ui.Click(ui.ByName<RadioButton>("Whole note")); // cannot fit on beat 4
        Notes(ui, 1)[^1].Duration.Should().Be(Duration.Quarter);
        ui.ByName<RadioButton>("Quarter note").IsChecked.Should().BeTrue("a refused change is not shown as made");
        ui.Vm.StatusMessage.Should().Contain("Too long");
    }

    [AvaloniaFact]
    public void ChoosingALengthWhileEntering_DoesNotTouchTheLastNote()
    {
        using var ui = WithNotes();
        ui.Click(ui.ByName<RadioButton>("Half note"));
        Notes(ui, 1).Should().OnlyContain(n => n.Duration == Duration.Quarter);
    }
}
