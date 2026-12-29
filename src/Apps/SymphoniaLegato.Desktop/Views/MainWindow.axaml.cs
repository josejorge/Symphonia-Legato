// File: MainWindow.axaml.cs
// Description: Main window code-behind — wires ViewModel events (open/save/export requests) to
//   Avalonia file pickers and dialogs, and drives the per-format export pipeline.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-09-15
// Last edit date: 2026-12-28
// Version: 2.1.3

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.Desktop.Services;
using SymphoniaLegato.Desktop.ViewModels;
using SymphoniaLegato.ImportExport;
using SymphoniaLegato.PdfEngine;
using SymphoniaLegato.PlaybackEngine;

namespace SymphoniaLegato.Desktop.Views;

public sealed partial class MainWindow : Window
{
    private readonly ScorePngExporter? _pngExporter;
    private readonly ScorePdfExporter? _pdfExporter;
    private readonly ScoreSvgExporter? _svgExporter;
    private readonly SymphoniaLegato.ImportExport.MusicXmlExporter? _xmlExporter;
    private readonly ScoreToMidiConverter? _midiConverter;

    public MainWindow() => InitializeComponent();

    public MainWindow(
        ScorePngExporter pngExporter,
        ScorePdfExporter pdfExporter,
        ScoreSvgExporter svgExporter,
        MusicXmlExporter xmlExporter,
        ScoreToMidiConverter midiConverter) : this()
    {
        _pngExporter = pngExporter;
        _pdfExporter = pdfExporter;
        _svgExporter = svgExporter;
        _xmlExporter = xmlExporter;
        _midiConverter = midiConverter;

        DataContextChanged += OnDataContextChanged;
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        vm.PickOpenPath      = PickOpenPathAsync;
        vm.PickSavePath      = PickSavePathAsync;
        vm.AskUnsavedChanges = () => new UnsavedChangesWindow().ShowDialog<UnsavedChoice>(this);
        vm.ExitRequested            += (_, _)         => Close();
        vm.ManualRequested          += (_, _)         => new ManualWindow().Show(this);
        vm.AboutRequested           += (_, aboutVm)  => new AboutWindow(aboutVm).ShowDialog(this);
        vm.ShortcutsRequested       += (_, shortcutsVm) => new ShortcutsWindow(shortcutsVm).ShowDialog(this);
        vm.ScorePropertiesRequested += (_, propsVm)  => new ScorePropertiesWindow(propsVm).ShowDialog(this);
        vm.PluginManagerRequested   += (_, pluginVm) => new PluginManagerWindow(pluginVm).ShowDialog(this);
        vm.MidiSettingsRequested    += (_, midiVm)   => new MidiSettingsWindow(midiVm).ShowDialog(this);
        vm.SyncSettingsRequested    += (_, syncVm)   => new SyncSettingsWindow(syncVm).ShowDialog(this);
        vm.ExportRequested          += async (_, fmt) => await OnExportAsync(vm, fmt);
        vm.ThemeChangeRequested     += OnThemeChange;

        // Apply the theme MainWindowViewModel already restored from settings into
        // CurrentTheme — it couldn't raise ThemeChangeRequested for this before now,
        // since nothing was subscribed yet during its own construction.
        OnThemeChange(vm, vm.CurrentTheme);
    }

    private async Task<string?> PickOpenPathAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Score",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("All scores")      { Patterns = ["*.enscore", "*.musicxml", "*.xml", "*.mxl", "*.mid", "*.midi"] },
                new FilePickerFileType("Symphonia Score") { Patterns = ["*.enscore"] },
                new FilePickerFileType("MusicXML")        { Patterns = ["*.musicxml", "*.xml", "*.mxl"] },
                new FilePickerFileType("MIDI")            { Patterns = ["*.mid", "*.midi"] },
                new FilePickerFileType("All files")        { Patterns = ["*.*"] }
            ]
        });

        return files.Count > 0 ? files[0].Path.LocalPath : null;
    }

    private async Task<string?> PickSavePathAsync(string suggestedName)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Score As",
            SuggestedFileName = suggestedName,
            DefaultExtension = ".enscore",
            FileTypeChoices =
            [
                new FilePickerFileType("Symphonia Score") { Patterns = ["*.enscore"] }
            ]
        });

        return file?.Path.LocalPath;
    }

    private async Task OnExportAsync(MainWindowViewModel vm, string format)
    {
        var score = vm.CurrentScore;
        if (score is null) return;

        switch (format)
        {
            case "png":
                await ExportPngAsync(score, vm);
                break;

            case "pdf":
                await ExportPdfAsync(score, vm);
                break;

            case "svg":
                await ExportSvgAsync(score, vm);
                break;

            case "musicxml":
                await ExportMusicXmlAsync(score, vm);
                break;

            case "midi":
                await ExportMidiAsync(score, vm);
                break;
        }
    }

    private async Task ExportPngAsync(SymphoniaLegato.Core.Models.Score score, MainWindowViewModel vm)
    {
        if (_pngExporter is null) return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export PNG",
            DefaultExtension = ".png",
            FileTypeChoices = [new FilePickerFileType("PNG Image") { Patterns = ["*.png"] }]
        });
        if (file is null) return;

        vm.StatusMessage = "Rendering PNG…";
        try
        {
            var pages = _pngExporter.ExportAllPages(score, dpi: 150, zoom: 1.0);
            string dir = Path.GetDirectoryName(file.Path.LocalPath)!;
            string name = Path.GetFileNameWithoutExtension(file.Path.LocalPath);

            if (pages.Count == 1)
            {
                await File.WriteAllBytesAsync(file.Path.LocalPath, pages[0]);
            }
            else
            {
                for (int i = 0; i < pages.Count; i++)
                    await File.WriteAllBytesAsync(Path.Combine(dir, $"{name}_p{i + 1}.png"), pages[i]);
            }
            vm.StatusMessage = $"Exported {pages.Count} PNG page(s)";
        }
        catch (Exception ex)
        {
            vm.StatusMessage = $"PNG export failed: {ex.Message}";
        }
    }

    private async Task ExportPdfAsync(SymphoniaLegato.Core.Models.Score score, MainWindowViewModel vm)
    {
        if (_pngExporter is null || _pdfExporter is null) return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export PDF",
            DefaultExtension = ".pdf",
            FileTypeChoices = [new FilePickerFileType("PDF Document") { Patterns = ["*.pdf"] }]
        });
        if (file is null) return;

        vm.StatusMessage = "Generating PDF…";
        try
        {
            var pages = _pngExporter.ExportAllPages(score, dpi: 150);
            var pdfBytes = _pdfExporter.GenerateFromImages(score, pages);
            await File.WriteAllBytesAsync(file.Path.LocalPath, pdfBytes);
            vm.StatusMessage = $"PDF exported ({pages.Count} page(s))";
        }
        catch (Exception ex)
        {
            vm.StatusMessage = $"PDF export failed: {ex.Message}";
        }
    }

    private async Task ExportSvgAsync(SymphoniaLegato.Core.Models.Score score, MainWindowViewModel vm)
    {
        if (_svgExporter is null) return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export SVG",
            DefaultExtension = ".svg",
            FileTypeChoices = [new FilePickerFileType("SVG Vector") { Patterns = ["*.svg"] }]
        });
        if (file is null) return;

        vm.StatusMessage = "Generating SVG…";
        try
        {
            var pages = _svgExporter.ExportAllPages(score);
            // An SVG holds one page, so longer scores become name_p1.svg, name_p2.svg…
            string basePath = Path.ChangeExtension(file.Path.LocalPath, null);
            for (int i = 0; i < pages.Count; i++)
                await File.WriteAllTextAsync(pages.Count == 1 ? file.Path.LocalPath : $"{basePath}_p{i + 1}.svg", pages[i]);
            vm.StatusMessage = $"Exported {pages.Count} SVG page(s)";
        }
        catch (Exception ex)
        {
            vm.StatusMessage = $"SVG export failed: {ex.Message}";
        }
    }

    private async Task ExportMusicXmlAsync(SymphoniaLegato.Core.Models.Score score, MainWindowViewModel vm)
    {
        if (_xmlExporter is null) return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export MusicXML",
            DefaultExtension = ".xml",
            FileTypeChoices = [new FilePickerFileType("MusicXML") { Patterns = ["*.xml", "*.musicxml"] }]
        });
        if (file is null) return;

        try
        {
            await _xmlExporter.ExportAsync(score, file.Path.LocalPath);
            vm.StatusMessage = "MusicXML exported";
        }
        catch (Exception ex)
        {
            vm.StatusMessage = $"MusicXML export failed: {ex.Message}";
        }
    }

    private async Task ExportMidiAsync(SymphoniaLegato.Core.Models.Score score, MainWindowViewModel vm)
    {
        if (_midiConverter is null) return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export MIDI",
            DefaultExtension = ".mid",
            FileTypeChoices = [new FilePickerFileType("MIDI File") { Patterns = ["*.mid", "*.midi"] }]
        });
        if (file is null) return;

        try
        {
            var midiFile = _midiConverter.Convert(score, includeMetronome: false);
            midiFile.Write(file.Path.LocalPath, overwriteFile: true);
            vm.StatusMessage = "MIDI exported";
        }
        catch (Exception ex)
        {
            vm.StatusMessage = $"MIDI export failed: {ex.Message}";
        }
    }

    private void OnThemeChange(object? sender, AppTheme theme)
    {
        if (Avalonia.Application.Current is App app)
            app.SetTheme(theme);
    }

    private bool _closeConfirmed;

    /// <summary>Offers to save before the window closes, however it is closed.</summary>
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closeConfirmed || e.Cancel || DataContext is not MainWindowViewModel { IsDirty: true } vm) return;
        e.Cancel = true; // the question is asynchronous: stay open, close again if allowed
        if (!await vm.ConfirmLeaveScoreAsync()) return;
        _closeConfirmed = true;
        Close();
    }

    // ── Keyboard ──────────────────────────────────────────────────────

    /// <summary>
    /// Handles every shortcut while the key travels down to the focused control. Handling
    /// it on the way back up, as before, let a toolbar button that still had focus take
    /// Space for itself, so Play stopped working after any toolbar click.
    /// </summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { ScoreEditor: { } editor } vm) return;

        var focused = FocusManager?.GetFocusedElement() as Control;
        bool typing = focused is TextBox;
        // These use letters, arrows or Space themselves.
        bool ownsKeys = typing || focused is MenuItem or Menu or ComboBox or ComboBoxItem or Slider or ListBox or ListBoxItem;

        bool handled = e.KeyModifiers switch
        {
            KeyModifiers.Control                      => HandleCtrl(e.Key, vm, editor, typing, ownsKeys),
            KeyModifiers.Control | KeyModifiers.Shift => HandleCtrlShift(e.Key, vm, typing),
            KeyModifiers.Alt                          => !ownsKeys && HandleAlt(e.Key, editor),
            KeyModifiers.None                         => !ownsKeys && HandlePlain(e.Key, vm, editor),
            KeyModifiers.Shift                        => !ownsKeys && HandleShift(e.Key, editor),
            _                                         => false
        };
        if (handled) e.Handled = true;
    }

    private static bool Run(Action action) { action(); return true; }
    private static bool Run(System.Windows.Input.ICommand? command) { command?.Execute(null); return true; }

    private static bool HandleCtrl(Key key, MainWindowViewModel vm, ScoreEditorViewModel editor, bool typing, bool ownsKeys) => key switch
    {
        Key.N => Run(vm.NewScoreCommand),
        Key.O => Run(vm.OpenCommand),
        Key.S => Run(vm.SaveCommand),
        Key.Enter when !typing => Run(editor.AddLineCommand),
        // Text boxes have their own undo history.
        Key.Z when !typing => Run(vm.UndoCommand),
        Key.Y when !typing => Run(vm.RedoCommand),
        Key.OemPlus  or Key.Add      => Run(vm.ZoomInCommand),
        Key.OemMinus or Key.Subtract => Run(vm.ZoomOutCommand),
        Key.D0       or Key.NumPad0  => Run(vm.ZoomResetCommand),
        >= Key.D2 and <= Key.D7 when !ownsKeys => Run(() => editor.ToggleTupletCommand.Execute($"{key - Key.D0}")),
        >= Key.NumPad2 and <= Key.NumPad7 when !ownsKeys => Run(() => editor.ToggleTupletCommand.Execute($"{key - Key.NumPad0}")),
        Key.X when !ownsKeys => Run(editor.CutCommand),
        Key.C when !ownsKeys => Run(editor.CopyCommand),
        Key.V when !ownsKeys => Run(editor.PasteCommand),
        Key.A when !ownsKeys => Run(editor.SelectAllCommand),
        Key.Left  when !ownsKeys => Run(() => editor.MoveMeasure(-1)),
        Key.Right when !ownsKeys => Run(() => editor.MoveMeasure(1)),
        Key.Up    when !ownsKeys => Run(() => editor.ShiftSelectedOctave(1)),
        Key.Down  when !ownsKeys => Run(() => editor.ShiftSelectedOctave(-1)),
        _ => false
    };

    private static bool HandleCtrlShift(Key key, MainWindowViewModel vm, bool typing) => key switch
    {
        Key.S => Run(vm.SaveAsCommand),
        Key.Z when !typing => Run(vm.RedoCommand),
        Key.P => Run(vm.ShowScorePropertiesCommand),
        Key.G => Run(vm.ToggleGitHistoryCommand),
        Key.M => Run(vm.ToggleMetronomeCommand),
        Key.A => Run(vm.ToggleAIAssistantCommand),
        Key.Y => Run(vm.ShowSyncSettingsCommand),
        Key.OemPlus => Run(vm.ZoomInCommand), // "Ctrl +" needs Shift on many layouts
        _ => false
    };

    private static bool HandleAlt(Key key, ScoreEditorViewModel editor) => key switch
    {
        Key.Up   => Run(() => editor.MoveStaff(-1)),
        Key.Down => Run(() => editor.MoveStaff(1)),
        Key.D1 or Key.NumPad1 => Run(() => editor.SelectVoiceCommand.Execute("1")),
        Key.D2 or Key.NumPad2 => Run(() => editor.SelectVoiceCommand.Execute("2")),
        _ => false
    };

    private static NoteName? LetterOf(Key key) => key switch
    {
        Key.A => NoteName.A, Key.B => NoteName.B, Key.C => NoteName.C, Key.D => NoteName.D,
        Key.E => NoteName.E, Key.F => NoteName.F, Key.G => NoteName.G, _ => null
    };

    /// <summary>Shift+letter stacks a pitch onto the selected note (chord entry); Shift+arrow
    /// extends the selection.</summary>
    private static bool HandleShift(Key key, ScoreEditorViewModel editor) => key switch
    {
        Key.Left  => Run(() => editor.ExtendSelection(-1)),
        Key.Right => Run(() => editor.ExtendSelection(1)),
        _ => LetterOf(key) is { } name && Run(() => editor.AddPitchToSelectedNote(name))
    };

    private static bool HandlePlain(Key key, MainWindowViewModel vm, ScoreEditorViewModel editor)
    {
        if (LetterOf(key) is { } name) return Run(() => editor.EnterNoteByName(name));
        if (key is >= Key.D1 and <= Key.D6) return Run(() => editor.SetDurationByIndex(key - Key.D1));
        if (key is >= Key.NumPad1 and <= Key.NumPad6) return Run(() => editor.SetDurationByIndex(key - Key.NumPad1));

        return key switch
        {
            Key.N => Run(editor.ToggleInputModeCommand),
            Key.R => Run(editor.ToggleRestCommand),
            Key.Q => Run(editor.ShortenNoteCommand),
            Key.W => Run(editor.LengthenNoteCommand),
            Key.S => Run(editor.ToggleSlurCommand),
            Key.T => Run(editor.ToggleTieCommand),
            Key.OemPeriod or Key.Decimal => Run(editor.ToggleDotCommand),
            Key.Delete or Key.Back       => Run(editor.DeleteSelectedNoteCommand),

            Key.Left  => Run(() => editor.MoveSelection(-1)),
            Key.Right => Run(() => editor.MoveSelection(1)),
            Key.Up    => Run(() => editor.StepSelectedPitch(1)),
            Key.Down  => Run(() => editor.StepSelectedPitch(-1)),
            Key.Home  => Run(() => editor.SelectEdge(last: false)),
            Key.End   => Run(() => editor.SelectEdge(last: true)),

            Key.Space  => Run(vm.PlaybackVm?.PlayPauseCommand),
            Key.Escape => editor.CancelSlur() || editor.CloseNoteCard() || Run(vm.PlaybackVm?.StopCommand),
            Key.L      => Run(vm.PlaybackVm?.ToggleLoopCommand),
            Key.F1     => Run(vm.ShowManualCommand),
            _ => false
        };
    }
}
