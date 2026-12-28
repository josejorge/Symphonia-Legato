// File: WorkflowUiTests.cs
// Description: Whole-task tests against the real main window: save and reopen, unsaved changes, undo, slurs and ties, signatures, long scores, dialogs.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.Desktop.ViewModels;
using SymphoniaLegato.Desktop.Views;
using Xunit;

namespace SymphoniaLegato.Desktop.Tests;

public sealed class WorkflowUiTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("symphonia-ui").FullName;
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string Text(UiHarness ui) => ui.Names(ui.Treble) + " | " + ui.Names(ui.Bass);

    [AvaloniaFact]
    public async Task SaveThenOpen_KeepsBothHands()
    {
        using var ui = new UiHarness();
        ui.ClickStaff(0, 1, 1, 0.05);
        ui.ClickStaff(1, 1, 5, 0.05);
        ui.ClickStaff(1, 2, 1, 0.05);
        string before = Text(ui), path = Path.Combine(_dir, "a.enscore");
        (await ui.Vm.SaveToPathAsync(path)).Should().BeTrue();
        ui.Vm.NewScoreCommand.Execute(null);
        ui.Pump();
        Text(ui).Should().NotBe(before);

        await ui.Vm.OpenFromPathAsync(path);
        ui.Pump();

        Text(ui).Should().Be(before);
        ui.ClickStaff(0, 1, 5, 0.9); // the reopened score is still editable
        ui.Names(ui.Treble).Should().StartWith("E4 B4");
    }

    [AvaloniaTheory]
    [InlineData(UnsavedChoice.Cancel, true)]
    [InlineData(UnsavedChoice.Discard, false)]
    public void NewScore_AsksBeforeDroppingUnsavedWork(UnsavedChoice answer, bool workKept)
    {
        using var ui = new UiHarness();
        int asked = 0;
        ui.Vm.AskUnsavedChanges = () => { asked++; return Task.FromResult(answer); };
        ui.ClickStaff(0, 1, 1, 0.05);
        ui.Vm.NewScoreCommand.Execute(null);
        ui.Pump();
        asked.Should().Be(1);
        ui.Names(ui.Treble).Contains("E4").Should().Be(workKept);
    }

    [AvaloniaFact]
    public void OpeningABrokenFile_KeepsTheCurrentScore()
    {
        using var ui = new UiHarness();
        ui.ClickStaff(0, 1, 1, 0.05);
        string path = Path.Combine(_dir, "broken.enscore");
        File.WriteAllText(path, "not a zip");
        ui.Vm.OpenRecentCommand.Execute(path);
        ui.Pump();
        ui.Names(ui.Treble).Should().Contain("E4");
    }

    [AvaloniaFact]
    public void EveryEdit_CanBeUndoneAndRedone()
    {
        using var ui = new UiHarness();
        string Snapshot() => Text(ui) + string.Join(";", ui.Score.Parts[0].Staves.SelectMany(s => s.Measures.OrderBy(m => m.Number)).Select(m =>
            $"{m.Number}/{m.TimeSignature}/{m.KeySignatureChange}/{m.ClefChange}/{m.Slurs.Count}/{m.Dynamics.Count}/" +
            string.Join(",", m.Notes.Select(n => $"{n.IsTiedTo}{n.Articulation}{n.TickOffset}"))));

        var states = new List<string>();
        void Do(Action edit) { states.Add(Snapshot()); edit(); ui.Pump(); }
        Do(() => ui.ClickStaff(0, 1, 5, 0.05));
        Do(() => ui.Press(PhysicalKey.B));
        Do(() => ui.Press(PhysicalKey.ArrowLeft));
        Do(() => ui.Editor.ToggleTieCommand.Execute(null));
        Do(() => ui.Editor.SetArticulationCommand.Execute(Articulation.Staccato));
        Do(() => ui.Editor.AddDynamicCommand.Execute(DynamicLevel.Ff));
        Do(() => ui.Editor.SetKeySignatureCommand.Execute("2"));
        Do(() => ui.Editor.InsertMeasureCommand.Execute(null));
        Do(() => ui.Editor.TransposeCommand.Execute("2"));
        string final = Snapshot();

        int undone = 0;
        while (ui.Editor.Editor!.CanUndo && undone < 50) { ui.Press(PhysicalKey.Z, RawInputModifiers.Control); undone++; }
        Snapshot().Should().Be(states[0]);
        for (int i = 0; i < undone; i++) ui.Press(PhysicalKey.Y, RawInputModifiers.Control);
        Snapshot().Should().Be(final);
        undone.Should().BeGreaterThanOrEqualTo(8);
    }

    [AvaloniaFact]
    public void Slur_IsDrawnByClickingItsTwoEnds()
    {
        using var ui = new UiHarness();
        ui.ClickStaff(0, 1, 1, 0.05);
        ui.ClickStaff(0, 1, 5, 0.9);
        var notes = ui.Treble.Measures[0].Notes;
        ui.ClickNote(0, notes[0]);
        ui.Editor.ToggleSlurCommand.Execute(null);
        ui.ClickNote(0, notes[1]);
        ui.Treble.Measures[0].Slurs.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { StartNoteId = notes[0].Id, EndNoteId = notes[1].Id });
        ui.Screenshot("slur");
    }

    [AvaloniaFact]
    public void LongScore_FlowsOverPages_AndTheLastPageIsEditable()
    {
        using var ui = new UiHarness();
        ui.Editor.AddMeasuresCommand.Execute("150");
        ui.Pump();
        var pages = ui.Editor.LayoutResult!.Pages;
        pages.Count.Should().BeGreaterThan(1);
        pages.Should().OnlyContain(p => p.Systems.All(s => s.Y + s.Height <= p.HeightPx));

        int last = ui.Treble.Measures.Max(m => m.Number);
        ui.Editor.InputMode = true;
        ui.Editor.EnterNoteAtPosition(ui.Treble.Id, last, 5, Clef.Treble, ui.Score.InitialKeySignature);
        ui.Pump();
        ui.Treble.GetMeasure(last)!.Notes.Should().ContainSingle();
        ui.Screenshot("long-score-end");
    }

    [AvaloniaFact]
    public void RichScore_Renders()
    {
        using var ui = new UiHarness();
        ui.Vm.LoadDemoScoreCommand.Execute(null);
        ui.Pump();
        ui.Score.Parts.SelectMany(p => p.Staves).SelectMany(s => s.Measures).SelectMany(m => m.Notes).Should().NotBeEmpty();
        ui.Screenshot("demo");
    }

    [AvaloniaFact]
    public void Dialogs_CanBeOpenedTwice_AndClosedFromTheirButton()
    {
        using var ui = new UiHarness();
        foreach (var open in new Func<Window>[]
        {
            () => new AboutWindow(ui.Services.GetRequiredService<AboutViewModel>()),
            () => new ShortcutsWindow(ui.Services.GetRequiredService<ShortcutsViewModel>()),
            () => new ScorePropertiesWindow(ui.Services.GetRequiredService<ScorePropertiesViewModel>()),
            () => new PluginManagerWindow(ui.Services.GetRequiredService<PluginManagerViewModel>()),
            () => new MidiSettingsWindow(ui.Services.GetRequiredService<MidiSettingsViewModel>()),
            () => new SyncSettingsWindow(ui.Services.GetRequiredService<SyncSettingsViewModel>())
        })
            for (int round = 0; round < 2; round++)
            {
                var window = open();
                window.Show();
                ui.Pump();
                window.IsVisible.Should().BeTrue();
                if (window.DataContext is ScorePropertiesViewModel properties) properties.CancelCommand.Execute(null);
                else ((dynamic)window.DataContext!).CloseCommand.Execute(null);
                ui.Pump();
                window.IsVisible.Should().BeFalse(window.GetType().Name + " round " + round);
            }
    }

    [AvaloniaFact]
    public async Task SyncPush_CopiesTheOpenScore()
    {
        using var ui = new UiHarness();
        var sync = ui.Services.GetRequiredService<SyncSettingsViewModel>();
        sync.SyncFolder = Path.Combine(_dir, "cloud");
        await sync.PushCurrentScoreCommand.ExecuteAsync(null);
        sync.StatusText.Should().Contain("Save the score first");

        await ui.Vm.SaveToPathAsync(Path.Combine(_dir, "song.enscore"));
        await sync.PushCurrentScoreCommand.ExecuteAsync(null);
        File.Exists(Path.Combine(_dir, "cloud", "song.enscore")).Should().BeTrue();
    }
}
