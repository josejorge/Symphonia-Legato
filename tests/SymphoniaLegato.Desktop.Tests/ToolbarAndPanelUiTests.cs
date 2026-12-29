// File: ToolbarAndPanelUiTests.cs
// Description: Drives the real window the way a user does — piano keys, metronome, note palette, new lines and side panels.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using FluentAssertions;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.Desktop.Controls;
using SymphoniaLegato.Desktop.Services;
using SymphoniaLegato.Desktop.ViewModels;
using SymphoniaLegato.Desktop.Views;
using Xunit;

namespace SymphoniaLegato.Desktop.Tests;

public sealed class ToolbarAndPanelUiTests
{
    // ── Piano ─────────────────────────────────────────────────────────

    /// <summary>Clicks a key where it is drawn: near its bottom if white, near the top if black.</summary>
    private static void ClickKey(UiHarness ui, int midi, RawInputModifiers mods = RawInputModifiers.None)
    {
        var piano = ui.Window.GetVisualDescendants().OfType<PianoKeyboardControl>().Single();
        var whites = piano.Keys!.Where(k => !k.IsBlack).ToList();
        double keyWidth = piano.Bounds.Width / whites.Count;
        int white = whites.FindIndex(k => k.Pitch.MidiNumber == midi);
        var point = white >= 0
            ? new Point((white + 0.5) * keyWidth, piano.Bounds.Height * 0.9)
            : new Point((whites.FindIndex(k => k.Pitch.MidiNumber == midi - 1) + 0.95) * keyWidth, piano.Bounds.Height * 0.2);
        ui.ClickAt(piano.TranslatePoint(point, ui.Window)!.Value, mods);
    }

    [AvaloniaFact]
    public void PianoKeys_WriteNotesOnTheSheet_AndSoundOnce()
    {
        using var ui = new UiHarness();
        foreach (int midi in new[] { 60, 62, 64, 66 }) ClickKey(ui, midi);
        ui.Names(ui.Treble).Should().Be("C4 D4 E4 F#4");
        ui.Engine.Previewed.Select(p => p.MidiNumber).Should().Equal(60, 62, 64, 66);
        ui.Screenshot("piano-entry");
    }

    [AvaloniaFact]
    public void PianoKeys_UseTheChosenLength_AndContinueInTheNextMeasure()
    {
        using var ui = new UiHarness();
        ui.Click(ui.ByName<RadioButton>("Half note"));
        foreach (int midi in new[] { 60, 62, 64 }) ClickKey(ui, midi);
        ui.Treble.Measures[0].Notes.Should().HaveCount(2).And.OnlyContain(n => n.Duration.Value == NoteValue.Half);
        ui.Treble.Measures[1].Notes.Should().ContainSingle();
    }

    [AvaloniaFact]
    public void PianoKeys_AreSpelledForTheKeySignature()
    {
        using var ui = new UiHarness();
        ui.Editor.SetKeySignatureCommand.Execute("-2"); // B flat major
        ClickKey(ui, 70);
        ClickKey(ui, 65);
        var written = ui.Treble.Measures[0].Notes.Select(n => n.Pitch!.Value).ToList();
        written[0].Should().Be(new Pitch(NoteName.B, Accidental.Flat, 4));
        written[1].Should().Be(new Pitch(NoteName.F, Accidental.Natural, 4));
    }

    [AvaloniaFact]
    public void ShiftClickOnPiano_BuildsAChord()
    {
        using var ui = new UiHarness();
        ClickKey(ui, 60);
        ClickKey(ui, 64, RawInputModifiers.Shift);
        ui.Treble.Measures[0].Notes.Should().ContainSingle()
            .Which.ChordNotes.Should().ContainSingle().Which.MidiNumber.Should().Be(64);
    }

    [AvaloniaFact]
    public void PianoKeys_InSelectionMode_OnlySound()
    {
        using var ui = new UiHarness();
        ui.Click(ui.ByName<ToggleButton>("Toggle note entry mode"));
        ClickKey(ui, 60);
        ui.Treble.Measures[0].Notes.Should().BeEmpty();
        ui.Engine.Previewed.Should().ContainSingle();
    }

    // ── Metronome ─────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task Metronome_ClicksAudibly_WithAnAccentOnBeatOne()
    {
        using var ui = new UiHarness();
        ui.Click(ui.ByName<ToggleButton>("Toggle metronome"));
        ui.Vm.Metronome.Bpm = 400;            // 150 ms a beat keeps the test short
        ui.Vm.Metronome.BeatsPerMeasure = 2;
        ui.Click(ui.ByName<Button>("Start or stop metronome"));
        for (int i = 0; i < 100 && ui.Engine.Clicks.Count < 3; i++) await Task.Delay(20);
        ui.Click(ui.ByName<Button>("Start or stop metronome"));
        ui.Engine.Clicks.Take(3).Should().Equal(ClickKind.Downbeat, ClickKind.Beat, ClickKind.Downbeat);
        ui.Vm.Metronome.IsRunning.Should().BeFalse();
    }

    // ── New lines ─────────────────────────────────────────────────────

    [AvaloniaFact]
    public void NewLineButton_AddsALineOfMusic_AndUndoRemovesIt()
    {
        using var ui = new UiHarness();
        ui.Click(ui.ByName<Button>("Add line"));
        ui.Click(ui.ByName<Button>("Add line"));
        Lines(ui).Should().Equal("1-4", "5-8", "9-12");
        ui.Screenshot("three-lines");
        ui.Press(PhysicalKey.Z, RawInputModifiers.Control);
        Lines(ui).Should().Equal("1-4", "5-8");
        ui.Press(PhysicalKey.Enter, RawInputModifiers.Control);
        Lines(ui).Should().Equal("1-4", "5-8", "9-12");
    }

    [AvaloniaFact]
    public void LineBreak_SplitsAndRejoins_AndSurvivesDeletingItsFirstMeasure()
    {
        using var ui = new UiHarness();
        ui.Editor.SelectedMeasure = 3;
        ui.Editor.ToggleLineBreakCommand.Execute(null);
        Lines(ui).Should().Equal("1-2", "3-4");
        ui.Editor.DeleteMeasureCommand.Execute(null);
        Lines(ui).Should().Equal("1-2", "3-3");
        ui.Editor.Editor!.Undo();
        Lines(ui).Should().Equal("1-2", "3-4");
        ui.Treble.Measures.Select(m => m.StartsNewLine).Should().Equal(false, false, true, false);
        ui.Editor.SelectedMeasure = 3;
        ui.Editor.ToggleLineBreakCommand.Execute(null);
        Lines(ui).Should().Equal("1-4");
    }

    private static IEnumerable<string> Lines(UiHarness ui) => ui.Editor.LayoutResult!.Pages
        .SelectMany(p => p.Systems).Select(s => $"{s.FirstMeasure}-{s.LastMeasure}");

    // ── Palette ───────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Palette_ArmsAccidental_ThenShowsItIsUsedUp()
    {
        using var ui = new UiHarness();
        var sharp = ui.ByName<Button>("Force sharp accidental");
        ui.Click(sharp);
        sharp.Classes.Should().Contain("on");
        ui.ClickStaff(0, 1, 5);
        ui.Treble.Measures[0].Notes.Single().Pitch!.Value.Accidental.Should().Be(Accidental.Sharp);
        sharp.Classes.Should().NotContain("on");
    }

    [AvaloniaFact]
    public void Palette_InSelectionMode_ChangesTheSelectedNote()
    {
        using var ui = new UiHarness();
        ClickKey(ui, 60);
        ui.Click(ui.ByName<ToggleButton>("Toggle note entry mode"));
        ui.Click(ui.ByName<Button>("Force sharp accidental"));
        ui.Names(ui.Treble).Should().Be("C#4");
        ui.PickMark("Expression", "Staccato");
        ui.Treble.Measures[0].Notes[0].Articulation.Should().Be(Articulation.Staccato);
        ui.PickMark("Expression", "Crescendo");
        ui.Treble.Measures[0].Hairpins.Should().ContainSingle();
    }

    [AvaloniaTheory]
    [InlineData(1400, 900)]
    [InlineData(900, 600)]
    public void EveryToolIsFullyVisible_AtAnyWindowSize(double width, double height)
    {
        using var ui = new UiHarness();
        (ui.Window.Width, ui.Window.Height) = (width, height);
        ui.Pump();
        var tools = ui.Window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("tool") && b.IsEffectivelyVisible).ToList();
        tools.Should().HaveCountGreaterThan(40);
        foreach (var tool in tools)
        {
            var topLeft = tool.TranslatePoint(default, ui.Window)!.Value;
            new Rect(ui.Window.ClientSize).Contains(new Rect(topLeft, tool.Bounds.Size)).Should()
                .BeTrue($"{Avalonia.Automation.AutomationProperties.GetName(tool)} at {topLeft}");
        }
        ui.Canvas.FindAncestorOfType<ScrollViewer>()!.Bounds.Height.Should().BeGreaterThan(200, "the sheet needs room");
        ui.Screenshot($"window-{width}");
    }

    // ── Side panels ───────────────────────────────────────────────────

    [AvaloniaFact]
    public void SidePanels_ShowOneAtATime_AndClose()
    {
        using var ui = new UiHarness();
        foreach (var (toggle, title) in new[] { ("Toggle mixer", "Mixer"), ("Toggle metronome", "Metronome"),
                     ("Toggle git history panel", "Version history"), ("Toggle AI assistant", "AI assistant") })
        {
            ui.Click(ui.ByName<ToggleButton>(toggle));
            ui.Vm.SidePanelTitle.Should().Be(title);
            new[] { ui.Vm.ShowMixer, ui.Vm.ShowMetronome, ui.Vm.ShowGitHistory, ui.Vm.ShowAIAssistant }
                .Count(open => open).Should().Be(1);
        }
        ui.Click(ui.ByName<Button>("Close side panel"));
        ui.Vm.HasSidePanel.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData(AppTheme.Dark)]
    [InlineData(AppTheme.Light)]
    [InlineData(AppTheme.HighContrast)]
    public void SidePanels_FitTheirWidth_InEveryTheme(AppTheme theme)
    {
        using var ui = new UiHarness();
        try
        {
            ((App)Application.Current!).SetTheme(theme);
            foreach (var toggle in new[] { "Toggle mixer", "Toggle metronome", "Toggle git history panel", "Toggle AI assistant" })
            {
                ui.Click(ui.ByName<ToggleButton>(toggle));
                ui.Screenshot($"{theme}-{toggle.Split(' ')[1]}");
                NoTextIsCutOff(ui.Window);
            }
        }
        finally { ((App)Application.Current!).SetTheme(AppTheme.Dark); }
    }

    private static void NoTextIsCutOff(Window window)
    {
        foreach (var text in window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible
                     && t.Text?.Length > 0 && t.TextTrimming == TextTrimming.None))
        {
            text.TextLayout.Width.Should()
                .BeLessThanOrEqualTo(text.Bounds.Width + 1, $"'{text.Text}' is cut off");
            text.TranslatePoint(new Point(text.Bounds.Width, 0), window)!.Value.X.Should()
                .BeLessThanOrEqualTo(window.ClientSize.Width, $"'{text.Text}' runs out of the window");
        }
        // Numbers squeezed by their own up/down buttons.
        foreach (var box in window.GetVisualDescendants().OfType<NumericUpDown>().Where(b => b.IsEffectivelyVisible))
        {
            var number = box.GetVisualDescendants().OfType<TextPresenter>().First();
            var room = number.FindAncestorOfType<ScrollContentPresenter>()!.Bounds.Width;
            number.TextLayout.WidthIncludingTrailingWhitespace.Should()
                .BeLessThanOrEqualTo(room, $"the number '{number.Text}' is cut off");
        }
    }

    /// <summary>A lit button must stay readable: its icon may not take the button's own colour.</summary>
    [AvaloniaTheory]
    [InlineData(AppTheme.Dark)]
    [InlineData(AppTheme.Light)]
    [InlineData(AppTheme.HighContrast)]
    public void ActiveTools_ContrastWithTheirBackground(AppTheme theme)
    {
        using var ui = new UiHarness();
        try
        {
            ((App)Application.Current!).SetTheme(theme);
            ui.Pump();
            var active = ui.Window.GetVisualDescendants().OfType<ToggleButton>()
                .Where(b => b.Classes.Contains("tool") && b.IsChecked == true && b.IsEffectivelyVisible).ToList();
            active.Should().HaveCountGreaterThan(2);
            foreach (var button in active)
            {
                var back = ((ISolidColorBrush)button.Background!).Color;
                var icon = button.GetVisualDescendants().OfType<Control>().First(c => c is SymbolIcon or NotationTile);
                var fore = ((ISolidColorBrush)TextElement.GetForeground(icon)!).Color;
                Contrast(fore, back).Should().BeGreaterThan(3, $"{theme}: {fore} on {back}");
            }
        }
        finally { ((App)Application.Current!).SetTheme(AppTheme.Dark); }
    }

    /// <summary>WCAG contrast ratio.</summary>
    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte c) { double v = c / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [AvaloniaTheory]
    [InlineData(AppTheme.Dark)]
    [InlineData(AppTheme.Light)]
    public void Dialogs_ShowAllTheirText(AppTheme theme)
    {
        using var ui = new UiHarness();
        T Vm<T>() where T : notnull => (T)ui.Services.GetService(typeof(T))!;
        try
        {
            ((App)Application.Current!).SetTheme(theme);
            Window[] dialogs =
            [
                new AboutWindow(Vm<AboutViewModel>()), new ShortcutsWindow(Vm<ShortcutsViewModel>()),
                new ScorePropertiesWindow(Vm<ScorePropertiesViewModel>()), new PluginManagerWindow(Vm<PluginManagerViewModel>()),
                new MidiSettingsWindow(Vm<MidiSettingsViewModel>()), new SyncSettingsWindow(Vm<SyncSettingsViewModel>()),
                new UnsavedChangesWindow()
            ];
            foreach (var dialog in dialogs)
            {
                dialog.Show();
                ui.Pump();
                ui.Screenshot($"dialog-{theme}-{dialog.GetType().Name}", dialog);
                NoTextIsCutOff(dialog);
                dialog.Close();
            }
        }
        finally { ((App)Application.Current!).SetTheme(AppTheme.Dark); }
    }

    [AvaloniaFact]
    public void Window_HasAnIcon()
    {
        using var ui = new UiHarness();
        ui.Window.Icon.Should().NotBeNull();
    }
}
