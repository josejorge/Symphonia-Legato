// File: MainWindowViewModel.cs
// Description: Top-level view model for the main window — menu commands, file open/save/export requests, and theme switching.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 2.4.0

using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.Desktop.Services;
using SymphoniaLegato.NotationEngine;

namespace SymphoniaLegato.Desktop.ViewModels;

/// <summary>Answer to "you have unsaved changes".</summary>
public enum UnsavedChoice { Save, Discard, Cancel }

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly IScoreRepository _repository;
    private readonly IPlaybackEngine _playback;
    private readonly ILogger<MainWindowViewModel> _logger;
    private readonly AboutViewModel _aboutVm;
    private readonly ShortcutsViewModel _shortcutsVm;
    private readonly ScorePropertiesViewModel _scorePropertiesVm;
    private readonly GitHistoryViewModel _gitHistoryVm;
    private readonly PluginManagerViewModel _pluginManagerVm;
    private readonly MidiSettingsViewModel _midiSettingsVm;
    private readonly SyncSettingsViewModel _syncSettingsVm;
    private readonly AIAssistantViewModel _aiVm;
    private readonly AppSettingsService _settings;
    private const int MaxRecentFiles = 10;

    [ObservableProperty] private string _title = "Symphonia Legato";
    [ObservableProperty] private bool _isDirty;
    [ObservableProperty] private string? _currentFilePath;
    [ObservableProperty] private ScoreEditorViewModel? _scoreEditor;
    [ObservableProperty] private PlaybackViewModel? _playbackVm;
    [ObservableProperty] private MixerViewModel? _mixerVm;
    [ObservableProperty] private PianoKeyboardViewModel? _pianoKeyboard;
    [ObservableProperty] private bool _showMixer;
    [ObservableProperty] private bool _showPianoKeyboard = true;
    [ObservableProperty] private bool _showGitHistory;
    [ObservableProperty] private bool _showMetronome;
    [ObservableProperty] private bool _showAIAssistant;
    [ObservableProperty] private AppTheme _currentTheme = AppTheme.Dark;
    [ObservableProperty] private double _zoom = 1.0;
    [ObservableProperty] private string _statusMessage = "Ready";

    public GitHistoryViewModel   GitHistory   => _gitHistoryVm;
    public MetronomeViewModel    Metronome    { get; }
    public AIAssistantViewModel  AIAssistant  => _aiVm;
    public ObservableCollection<string> RecentFiles { get; } = [];

    public MainWindowViewModel(
        IScoreRepository repository,
        IPlaybackEngine playback,
        ScoreEditorViewModel scoreEditor,
        PlaybackViewModel playbackVm,
        MixerViewModel mixerVm,
        PianoKeyboardViewModel pianoKeyboard,
        AboutViewModel aboutVm,
        ShortcutsViewModel shortcutsVm,
        ScorePropertiesViewModel scorePropertiesVm,
        GitHistoryViewModel gitHistoryVm,
        PluginManagerViewModel pluginManagerVm,
        MidiSettingsViewModel midiSettingsVm,
        SyncSettingsViewModel syncSettingsVm,
        MetronomeViewModel metronomeVm,
        AIAssistantViewModel aiAssistantVm,
        AppSettingsService settings,
        ILogger<MainWindowViewModel> logger)
    {
        _repository = repository;
        _playback = playback;
        _logger = logger;
        _aboutVm = aboutVm;
        _shortcutsVm = shortcutsVm;
        _scorePropertiesVm = scorePropertiesVm;
        _gitHistoryVm = gitHistoryVm;
        _pluginManagerVm = pluginManagerVm;
        _midiSettingsVm = midiSettingsVm;
        _syncSettingsVm = syncSettingsVm;
        _aiVm = aiAssistantVm;
        _settings = settings;
        Metronome = metronomeVm;

        ScoreEditor   = scoreEditor;
        PlaybackVm    = playbackVm;
        MixerVm       = mixerVm;
        PianoKeyboard = pianoKeyboard;

        // Playback always rebuilds from the live score when Play is pressed.
        PlaybackVm.ScoreProvider = () => ScoreEditor?.Editor?.Score;

        PlaybackVm.SelectedMeasures = () => ScoreEditor?.SelectedMeasures;

        // Drive the on-sheet playback cursor from engine position updates, and
        // hide it whenever playback returns to the Stopped state.
        _playback.PositionChanged += OnPlaybackPositionChanged;
        PlaybackVm.PropertyChanged += OnPlaybackVmPropertyChanged;

        // Pressing a piano key writes the note at the caret, like typing its letter.
        PianoKeyboard.WriteNote = (pitch, asChord) => ScoreEditor?.EnterPitch(pitch, asChord) ?? false;

        // Clicking a note arms "play from here". A cleared selection also reports 0, but
        // hides the cursor first; only a real click moves the learning mode.
        ScoreEditor.PlaybackStartTickChanged += (_, tick) =>
        {
            PlaybackVm.StartTick = tick;
            if (ScoreEditor.PlaybackTick >= 0) PianoKeyboard.JumpTo(tick);
        };

        PianoKeyboard.ScoreProvider = PlaybackVm.ScoreProvider;
        PianoKeyboard.StartTick     = () => PlaybackVm.StartTick;
        PianoKeyboard.ShowPosition  = tick => ScoreEditor.PlaybackTick = tick;
        PianoKeyboard.Loop          = () => PlaybackVm.Loop;
        PianoKeyboard.StopPlayback  = () => PlaybackVm.StopCommand.ExecuteAsync(null);

        // Mixer tweaks write back into the current score's Staff objects directly
        // (see MixerViewModel) rather than through the undo/redo command system —
        // mark the score dirty so Save captures them and the title bar's "•" shows.
        // Subscribed once here (not per-LoadScore) since MixerVm itself never changes.
        ScoreEditor.StatusReported += (_, message) => StatusMessage = message;

        // Score Properties edits the score directly; redraw and mark it unsaved.
        _scorePropertiesVm.ApplyTimeSignature = meter =>
        {
            bool ok = ScoreEditor?.Editor?.ChangeTimeSignature(1, meter) ?? false;
            if (!ok) StatusMessage = $"Some measures hold more than {meter} allows — the time signature was not changed";
            return ok;
        };
        _scorePropertiesVm.Applied += (_, _) => ScoreEditor?.Editor?.MarkDirty();
        _syncSettingsVm.CurrentScorePath = () => CurrentFilePath;
        _syncSettingsVm.PullScoreRequested += async (_, path) => await OpenRecentAsync(path);
        // The assistant analyses whichever staff is being edited.
        ScoreEditor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScoreEditorViewModel.SelectedStaffId)) _aiVm.SetActiveStaff(ScoreEditor.SelectedStaffId);
        };
        _gitHistoryVm.ScoreRestored += async (_, path) => await OpenFromPathAsync(path);

        MixerVm.MixerChanged += (_, _) => ScoreEditor?.Editor?.MarkDirty();

        // Restore persisted preferences (recent files here; MIDI device and sync
        // folder restore themselves — see MidiSettingsViewModel/SyncSettingsViewModel).
        // Theme is restored into the CurrentTheme property only — nothing is
        // subscribed to ThemeChangeRequested yet this early in construction (MainWindow
        // wires it up once DataContext is set), so MainWindow applies the initial
        // value itself right after subscribing. See OnDataContextChanged.
        CurrentTheme = _settings.Current.Theme;
        foreach (var path in _settings.Current.RecentFiles.Where(File.Exists))
            RecentFiles.Add(path);

        _ = _playback.PrepareAsync();
        CreateNewScore();
    }

    // ── File ─────────────────────────────────────────────────────────

    /// <summary>Number of empty measures a new score starts with.</summary>
    private const int NewScoreMeasures = 4;

    /// <summary>Asks what to do with unsaved changes. Set by the window; with no window
    /// (tests, automation) nothing is asked.</summary>
    public Func<Task<UnsavedChoice>>? AskUnsavedChanges { get; set; }

    /// <summary>File pickers, supplied by the window. Null result = cancelled.</summary>
    public Func<Task<string?>>? PickOpenPath { get; set; }
    public Func<string, Task<string?>>? PickSavePath { get; set; }

    /// <summary>Call before replacing or closing the score. False means "stay here".</summary>
    public async Task<bool> ConfirmLeaveScoreAsync()
    {
        if (!IsDirty || AskUnsavedChanges is null) return true;
        return await AskUnsavedChanges() switch
        {
            UnsavedChoice.Save    => await SaveCoreAsync(),
            UnsavedChoice.Discard => true,
            _                     => false
        };
    }

    [RelayCommand]
    private async Task NewScoreAsync()
    {
        if (await ConfirmLeaveScoreAsync()) CreateNewScore();
    }

    private void CreateNewScore()
    {
        var score = Score.CreatePianoScore("Untitled");
        // Part of the new document, so it is neither "unsaved" nor undoable.
        NewEditor(score).AddMeasures(0, NewScoreMeasures);
        LoadScore(score);
        CurrentFilePath = null;
        StatusMessage = "New score created";
    }

    private static ScoreEditor NewEditor(Score score) =>
        new(score, Microsoft.Extensions.Logging.Abstractions.NullLogger<ScoreEditor>.Instance);

    [RelayCommand]
    private async Task OpenAsync()
    {
        if (PickOpenPath is null || !await ConfirmLeaveScoreAsync()) return;
        if (await PickOpenPath() is { } path) await OpenFromPathAsync(path);
    }

    [RelayCommand]
    private Task SaveAsync() => SaveCoreAsync();

    [RelayCommand]
    private Task SaveAsAsync() => SaveAsCoreAsync();

    /// <summary>Saves in place. Returns false if the user cancelled or saving failed.</summary>
    private async Task<bool> SaveCoreAsync()
    {
        // Imported MusicXML/MIDI would lose data if overwritten, so ask for a new name.
        bool ownFormat = string.Equals(Path.GetExtension(CurrentFilePath), ".enscore", StringComparison.OrdinalIgnoreCase);
        return CurrentFilePath is not null && ownFormat
            ? await SaveToPathAsync(CurrentFilePath)
            : await SaveAsCoreAsync();
    }

    private async Task<bool> SaveAsCoreAsync()
    {
        if (PickSavePath is null || CurrentScore is not { } score) return false;
        string name = CurrentFilePath is null ? score.Title : Path.GetFileNameWithoutExtension(CurrentFilePath);
        return await PickSavePath(name) is { } path && await SaveToPathAsync(path);
    }

    public async Task<bool> SaveToPathAsync(string path)
    {
        if (ScoreEditor?.Editor is not { } editor) return false;
        try
        {
            await _repository.SaveAsync(editor.Score, path);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Saving {Path} failed", path);
            StatusMessage = $"Could not save: {ex.Message}";
            return false;
        }
        editor.MarkSaved();
        CurrentFilePath = path;
        OnScoreChanged(this, EventArgs.Empty); // refresh the title and unsaved marker
        StatusMessage = $"Saved: {Path.GetFileName(path)}";
        AddToRecentFiles(path);
        _gitHistoryVm.SetScorePath(path);
        return true;
    }

    public async Task OpenFromPathAsync(string path)
    {
        Score? score;
        try
        {
            score = await _repository.LoadAsync(path);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Opening {Path} failed", path);
            StatusMessage = $"Could not open {Path.GetFileName(path)}: {ex.Message}";
            return;
        }
        if (score is null) { StatusMessage = $"Could not open {Path.GetFileName(path)}"; return; }
        LoadScore(score);
        CurrentFilePath = path;
        StatusMessage = $"Opened: {score.Title}" +
            (score.ImportWarnings.Count > 0 ? " — " + string.Join("; ", score.ImportWarnings) : "");
        AddToRecentFiles(path);
        _gitHistoryVm.SetScorePath(path);
    }

    /// <summary>Moves/inserts a path at the top of the recent-files list (capped, newest
    /// first) and persists it — recent files survive restarts, unlike every other
    /// setting before this pass (see docs/TODO.md).</summary>
    private void AddToRecentFiles(string path)
    {
        if (RecentFiles.Contains(path)) RecentFiles.Remove(path);
        RecentFiles.Insert(0, path);
        while (RecentFiles.Count > MaxRecentFiles)
            RecentFiles.RemoveAt(RecentFiles.Count - 1);

        _settings.Current.RecentFiles = RecentFiles.ToList();
        _settings.Save();
    }

    [RelayCommand]
    private async Task OpenRecentAsync(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        if (!File.Exists(path))
        {
            StatusMessage = $"File no longer exists: {Path.GetFileName(path)}";
            RecentFiles.Remove(path);
            _settings.Current.RecentFiles = RecentFiles.ToList();
            _settings.Save();
            return;
        }
        if (await ConfirmLeaveScoreAsync()) await OpenFromPathAsync(path);
    }

    // ── Edit ──────────────────────────────────────────────────────────

    [RelayCommand]
    private void Undo() => ScoreEditor?.Editor?.Undo();

    [RelayCommand]
    private void Redo() => ScoreEditor?.Editor?.Redo();

    // ── View ──────────────────────────────────────────────────────────

    // Zoom must drive the score editor's own Zoom (which recomputes layout);
    // the toolbar/menu used to change only this local Zoom value, so the canvas
    // never actually zoomed. We delegate to the editor and mirror its value
    // back here for the percentage label.
    [RelayCommand]
    private void ZoomIn()
    {
        if (ScoreEditor is null) return;
        ScoreEditor.ZoomInCommand.Execute(null);
        Zoom = ScoreEditor.Zoom;
    }

    [RelayCommand]
    private void ZoomOut()
    {
        if (ScoreEditor is null) return;
        ScoreEditor.ZoomOutCommand.Execute(null);
        Zoom = ScoreEditor.Zoom;
    }

    [RelayCommand]
    private void ZoomReset()
    {
        if (ScoreEditor is null) return;
        ScoreEditor.ZoomResetCommand.Execute(null);
        Zoom = ScoreEditor.Zoom;
    }

    // One side panel at a time: side by side they squeezed the sheet out of the window.
    partial void OnShowMixerChanged(bool value)       => SidePanelChanged(value, nameof(ShowMixer));
    partial void OnShowMetronomeChanged(bool value)   => SidePanelChanged(value, nameof(ShowMetronome));
    partial void OnShowGitHistoryChanged(bool value)  => SidePanelChanged(value, nameof(ShowGitHistory));
    partial void OnShowAIAssistantChanged(bool value) => SidePanelChanged(value, nameof(ShowAIAssistant));

    public bool HasSidePanel => ShowMixer || ShowMetronome || ShowGitHistory || ShowAIAssistant;

    public string SidePanelTitle => ShowMixer ? "Mixer" : ShowMetronome ? "Metronome"
        : ShowGitHistory ? "Version history" : "AI assistant";

    /// <summary>Opening a panel closes the others.</summary>
    private void SidePanelChanged(bool opened, string panel)
    {
        if (opened)
        {
            if (panel != nameof(ShowMixer))       ShowMixer       = false;
            if (panel != nameof(ShowMetronome))   ShowMetronome   = false;
            if (panel != nameof(ShowGitHistory))  ShowGitHistory  = false;
            if (panel != nameof(ShowAIAssistant)) ShowAIAssistant = false;
        }
        OnPropertyChanged(nameof(HasSidePanel));
        OnPropertyChanged(nameof(SidePanelTitle));
    }

    [RelayCommand]
    private void CloseSidePanel() =>
        ShowMixer = ShowMetronome = ShowGitHistory = ShowAIAssistant = false;

    [RelayCommand]
    private void ToggleMixer()         => ShowMixer         = !ShowMixer;
    [RelayCommand]
    private void TogglePianoKeyboard() => ShowPianoKeyboard = !ShowPianoKeyboard;

    [RelayCommand]
    private void ToggleLearning()
    {
        if (PianoKeyboard is not { } piano) return;
        piano.IsLearning = !piano.IsLearning;
        if (piano.IsLearning) ShowPianoKeyboard = true; // that is where the lights are
    }

    [RelayCommand]
    private void ToggleWaitForMe()
    {
        if (PianoKeyboard is not { } piano) return;
        piano.WaitForMe = !piano.WaitForMe;
        if (piano.WaitForMe) ShowPianoKeyboard = true;
    }
    [RelayCommand]
    private void ToggleGitHistory()  => ShowGitHistory  = !ShowGitHistory;
    [RelayCommand]
    private void ToggleMetronome()     => ShowMetronome     = !ShowMetronome;
    [RelayCommand]
    private void ToggleAIAssistant()   => ShowAIAssistant   = !ShowAIAssistant;
    /// <summary>Selects the app theme (Dark/Light/HighContrast) and persists it — bound
    /// to the three View ▸ Theme submenu items.</summary>
    [RelayCommand]
    private void SetTheme(AppTheme theme)
    {
        CurrentTheme = theme;
        ThemeChangeRequested?.Invoke(this, CurrentTheme);
        _settings.Current.Theme = CurrentTheme;
        _settings.Save();
    }

    /// <summary>Advances Dark → Light → HighContrast → Dark. The toolbar's one-button
    /// quick-access equivalent of the View ▸ Theme submenu (which offers direct selection).</summary>
    [RelayCommand]
    private void CycleTheme() => SetTheme(CurrentTheme switch
    {
        AppTheme.Dark  => AppTheme.Light,
        AppTheme.Light => AppTheme.HighContrast,
        _              => AppTheme.Dark
    });

    // ── Score Properties ──────────────────────────────────────────────

    [RelayCommand]
    private void ShowScoreProperties()
    {
        if (ScoreEditor?.Editor is null) return;
        _scorePropertiesVm.LoadFrom(ScoreEditor.Editor.Score);
        ScorePropertiesRequested?.Invoke(this, _scorePropertiesVm);
    }

    // ── Export ────────────────────────────────────────────────────────

    [RelayCommand]
    private void ExportMusicXml() => ExportRequested?.Invoke(this, "musicxml");

    [RelayCommand]
    private void ExportMidi() => ExportRequested?.Invoke(this, "midi");

    [RelayCommand]
    private void ExportPdf() => ExportRequested?.Invoke(this, "pdf");

    [RelayCommand]
    private void ExportPng() => ExportRequested?.Invoke(this, "png");

    [RelayCommand]
    private void ExportSvg() => ExportRequested?.Invoke(this, "svg");

    // ── Dialogs ───────────────────────────────────────────────────────

    [RelayCommand]
    private void Exit() => ExitRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ShowAbout() => AboutRequested?.Invoke(this, _aboutVm);

    [RelayCommand]
    private void ShowManual() => ManualRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ShowShortcuts() => ShortcutsRequested?.Invoke(this, _shortcutsVm);

    [RelayCommand]
    private void ShowPluginManager() => PluginManagerRequested?.Invoke(this, _pluginManagerVm);

    [RelayCommand]
    private void ShowMidiSettings() => MidiSettingsRequested?.Invoke(this, _midiSettingsVm);

    [RelayCommand]
    private void ShowSyncSettings() => SyncSettingsRequested?.Invoke(this, _syncSettingsVm);

    // ── Events (View opens the actual windows) ────────────────────────

    public event EventHandler? ExitRequested;
    public event EventHandler<AboutViewModel>? AboutRequested;
    public event EventHandler<ShortcutsViewModel>? ShortcutsRequested;
    public event EventHandler<ScorePropertiesViewModel>? ScorePropertiesRequested;
    public event EventHandler<PluginManagerViewModel>? PluginManagerRequested;
    public event EventHandler<MidiSettingsViewModel>? MidiSettingsRequested;
    public event EventHandler<SyncSettingsViewModel>? SyncSettingsRequested;
    public event EventHandler<string>? ExportRequested;   // payload: "pdf", "png", "svg", "musicxml", "midi"
    public event EventHandler? ManualRequested;
    public event EventHandler<AppTheme>? ThemeChangeRequested;

    // ── Helpers ───────────────────────────────────────────────────────

    private void LoadScore(Score score)
    {
        // Never keep playing the previous score behind the new one.
        PlaybackVm?.StopCommand.Execute(null);

        var editor = NewEditor(score);
        editor.ScoreChanged += OnScoreChanged;
        ScoreEditor?.Initialize(editor);
        PlaybackVm?.OnScoreReplaced();
        PianoKeyboard?.OnScoreReplaced();
        Title = $"{score.Title} — Symphonia Legato";
        IsDirty = false;

        // Populate the mixer with this score's staves (was never called, so the
        // mixer panel was always empty).
        MixerVm?.LoadScore(score);

        // Notify AI assistant with the first treble staff (if any)
        var firstStaff = score.Parts.SelectMany(p => p.Staves).FirstOrDefault();
        if (firstStaff is not null)
            _aiVm.LoadScore(score, firstStaff.Id);
    }

    private void OnScoreChanged(object? sender, EventArgs e)
    {
        IsDirty = ScoreEditor?.Editor?.IsDirty ?? false;
        Title = $"{ScoreEditor?.Editor?.Score.Title}{(IsDirty ? " •" : "")} — Symphonia Legato";
        PlaybackVm?.OnScoreChanged();
        PianoKeyboard?.OnScoreChanged();
    }

    public Score? CurrentScore => ScoreEditor?.Editor?.Score;

    // ── Playback cursor wiring ────────────────────────────────────────

    private void OnPlaybackPositionChanged(object? sender, PlaybackPositionChangedEventArgs e)
    {
        var score = ScoreEditor?.Editor?.Score;
        if (score is null) return;
        double bpm = Math.Max(1, score.InitialTempo);
        double ticks = e.Position.TotalSeconds * bpm / 60.0 * 1024.0;
        Dispatcher.UIThread.Post(() =>
        {
            // Back from performance time to the place on the paper, following repeats.
            if (ScoreEditor is not null) ScoreEditor.PlaybackTick = PlaybackOrder.Of(score).ToWritten(ticks);
        });
    }

    private void OnPlaybackVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlaybackViewModel.Loop))
        {
            if (ScoreEditor is not null) ScoreEditor.Loop = PlaybackVm?.Loop;
            PianoKeyboard?.OnLoopChanged();
        }
        if (e.PropertyName != nameof(PlaybackViewModel.State)) return;
        if (PlaybackVm?.State == PlaybackState.Playing) PianoKeyboard?.OnPlaybackStarted();
        if (PlaybackVm?.State == PlaybackState.Stopped)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (PianoKeyboard?.WaitForMe == true) return; // the cursor shows where it waits
                PianoKeyboard?.OnPlaybackStopped();
                if (ScoreEditor is not null) ScoreEditor.PlaybackTick = -1;
            });
        }
    }

    // ── Demo score ────────────────────────────────────────────────────

    [RelayCommand]
    private async Task LoadDemoScoreAsync()
    {
        if (!await ConfirmLeaveScoreAsync()) return;
        var score = Score.CreatePianoScore("Demo — Ode to Joy");
        var editor = NewEditor(score);

        editor.AddMeasures(0, 8);
        var treble = score.Parts[0].Staves[0];
        var bass   = score.Parts[0].Staves[1];

        // Beethoven's "Ode to Joy" theme (quarter notes), flowing 4 per 4/4 bar.
        int[] melody =
        {
            64, 64, 65, 67,  67, 65, 64, 62,  60, 60, 62, 64,  64, 62, 62, 62,
            64, 64, 65, 67,  67, 65, 64, 62,  60, 60, 62, 64,  62, 60, 60, 60
        };
        for (int i = 0; i < melody.Length; i++)
            AppendDemoNote(editor, treble, Clef.Treble, melody[i], 1 + i / 4);

        // Simple bass: one root whole note per bar (C, G alternating).
        int[] bassRoots = { 48, 43, 48, 43, 48, 43, 48, 43 };
        for (int bar = 0; bar < bassRoots.Length; bar++)
            AppendDemoNote(editor, bass, Clef.Bass, bassRoots[bar], bar + 1, whole: true);

        LoadScore(score);
        CurrentFilePath = null;
        StatusMessage = "Demo score loaded — press Play ▶ to hear it and watch the cursor.";
    }

    private static void AppendDemoNote(ScoreEditor editor, Staff staff, Clef clef,
        int midi, int measureNumber, bool whole = false)
    {
        var pitch = Pitch.FromMidi(midi);
        var note = new Note
        {
            Pitch         = pitch,
            Duration      = whole ? Duration.Whole : Duration.Quarter,
            StaffPosition = StaffPositionCalculator.Calculate(pitch, clef)
        };
        editor.AddNote(staff.Id, measureNumber, note);
    }
}
