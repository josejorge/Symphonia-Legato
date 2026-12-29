// File: UiHarness.cs
// Description: Headless test host: opens the real MainWindow and drives it with simulated mouse clicks and key presses.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.Desktop.Services;
using SymphoniaLegato.Desktop.Tests;
using SymphoniaLegato.Desktop.ViewModels;
using SymphoniaLegato.Desktop.Views;
using SymphoniaLegato.ImportExport;
using SymphoniaLegato.PdfEngine;
using SymphoniaLegato.PlaybackEngine;
using SymphoniaLegato.Rendering;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace SymphoniaLegato.Desktop.Tests;

/// <summary>Real App + real Skia rendering (so painting bugs surface), headless windowing.</summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure(() => new App(CompositionRoot.BuildServices(UiHarness.UseFakes)))
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>One open main window plus helpers phrased the way a user acts.</summary>
public sealed class UiHarness : IDisposable
{
    public MainWindow Window { get; }
    public MainWindowViewModel Vm { get; }
    public FakePlaybackEngine Engine { get; }
    public IServiceProvider Services { get; }

    /// <summary>Swaps out the MIDI hardware and the user's real settings folder.</summary>
    public static void UseFakes(IServiceCollection sc)
    {
        sc.AddSingleton<FakePlaybackEngine>();
        sc.AddSingleton<IPlaybackEngine>(sp => sp.GetRequiredService<FakePlaybackEngine>());
        sc.AddSingleton(_ => new AppSettingsService(NullLogger<AppSettingsService>.Instance,
            Path.Combine(Path.GetTempPath(), "symphonia-tests", Guid.NewGuid().ToString("N"))));
    }

    public UiHarness()
    {
        Services = CompositionRoot.BuildServices(UseFakes);
        Engine = Services.GetRequiredService<FakePlaybackEngine>();
        Vm = Services.GetRequiredService<MainWindowViewModel>();
        Window = new MainWindow(
            Services.GetRequiredService<ScorePngExporter>(),
            Services.GetRequiredService<ScorePdfExporter>(),
            Services.GetRequiredService<ScoreSvgExporter>(),
            Services.GetRequiredService<MusicXmlExporter>(),
            Services.GetRequiredService<ScoreToMidiConverter>()) { DataContext = Vm };
        // Tests that care about the unsaved-changes question replace this.
        Vm.AskUnsavedChanges = () => Task.FromResult(UnsavedChoice.Discard);
        Window.Show();
        Pump();
    }

    public ScoreEditorViewModel Editor => Vm.ScoreEditor!;
    public Score Score => Editor.Editor!.Score;
    public Staff Treble => Score.Parts[0].Staves[0];
    public Staff Bass => Score.Parts[0].Staves[1];
    public ScoreCanvas Canvas => Window.GetVisualDescendants().OfType<ScoreCanvas>().Single();

    /// <summary>Runs queued UI work, including layout and an actual paint.</summary>
    public void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    public void ClickAt(Point windowPoint, RawInputModifiers mods = RawInputModifiers.None)
    {
        Window.MouseMove(windowPoint, mods);
        Window.MouseDown(windowPoint, MouseButton.Left, mods);
        Window.MouseUp(windowPoint, MouseButton.Left, mods);
        Pump();
    }

    public void Click(Control c)
    {
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), Window)
            ?? throw new InvalidOperationException("Control is not visible");
        ClickAt(p);
    }

    /// <summary>Finds a control by its accessibility name.</summary>
    public T ByName<T>(string automationName) where T : Control =>
        Window.GetVisualDescendants().OfType<T>()
            .First(c => AutomationProperties.GetName(c) == automationName);

    public T ByTip<T>(string startsWith) where T : Control =>
        Window.GetVisualDescendants().OfType<T>()
            .First(c => (ToolTip.GetTip(c) as string)?.StartsWith(startsWith) == true);

    /// <summary>Opens a drawer of the pen tray and returns its tiles by name.</summary>
    public Dictionary<string, Button> OpenDrawer(string name)
    {
        var button = ByName<Button>($"{name} drawer");
        if (!button.Flyout!.IsOpen) Click(button);
        Pump();
        return ((Control)((Flyout)button.Flyout).Content!).GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("tile")).ToDictionary(b => AutomationProperties.GetName(b)!);
    }

    /// <summary>Clicks a tile where it is on screen; the drawer may be a window of its own.</summary>
    public void ClickTile(Button tile)
    {
        var root = (TopLevel)tile.GetVisualRoot()!;
        var point = tile.TranslatePoint(new Point(tile.Bounds.Width / 2, tile.Bounds.Height / 2), root)!.Value;
        root.MouseDown(point, MouseButton.Left);
        root.MouseUp(point, MouseButton.Left);
        Pump();
    }

    /// <summary>Picks one mark from a drawer and closes the drawer again.</summary>
    public void PickMark(string drawer, string mark)
    {
        ClickTile(OpenDrawer(drawer)[mark]);
        ByName<Button>($"{drawer} drawer").Flyout!.Hide();
        Pump();
    }

    /// <summary>Looks up where a staff position in a measure is on screen.</summary>
    public Point StaffPoint(int staffIndex, int measure, int staffPosition, double fraction = 0.5)
    {
        var staff = Editor.LayoutResult!.Pages[0].Systems.SelectMany(s => s.Staves)
            .Where(s => s.StaffId == Score.Parts[0].Staves[staffIndex].Id)
            .First(s => s.Measures.Any(m => m.MeasureNumber == measure));
        var m = staff.Measures.First(x => x.MeasureNumber == measure);
        double x = m.NotesStartX + (m.NotesEndX - m.NotesStartX) * fraction;
        double y = staff.Y + (9 - staffPosition) * staff.Height / 8.0;
        return Canvas.TranslatePoint(new Point(x, y), Window)!.Value;
    }

    public void ClickStaff(int staffIndex, int measure, int staffPosition, double fraction = 0.5) =>
        ClickAt(StaffPoint(staffIndex, measure, staffPosition, fraction));

    public void ClickNote(int staffIndex, Note note)
    {
        var el = Editor.LayoutResult!.Pages[0].Systems.SelectMany(s => s.Staves)
            .SelectMany(s => s.Measures).SelectMany(m => m.Elements).First(e => e.NoteId == note.Id);
        ClickAt(Canvas.TranslatePoint(new Point(el.X, el.Y), Window)!.Value);
    }

    public void Press(PhysicalKey key, RawInputModifiers mods = RawInputModifiers.None)
    {
        Window.KeyPressQwerty(key, mods);
        Window.KeyReleaseQwerty(key, mods);
        Pump();
    }

    public static string Names(IEnumerable<Note> notes) =>
        string.Join(" ", notes.OrderBy(n => n.TickOffset).Select(n => n.IsRest ? "R" : n.Pitch.ToString()));

    public string Names(Staff staff) => Names(staff.Measures.OrderBy(m => m.Number)
        .SelectMany(m => m.Notes.OrderBy(n => n.TickOffset)).Select((n, i) => n).ToList(), true);

    private static string Names(List<Note> ordered, bool _) =>
        string.Join(" ", ordered.Select(n => n.IsRest ? "R" : n.Pitch.ToString()));

    public void Screenshot(string name, Window? window = null)
    {
        var dir = Environment.GetEnvironmentVariable("SYMPHONIA_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Pump();
        Directory.CreateDirectory(dir);
        (window ?? Window).CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
    }

    public void Dispose() => Window.Close();
}
