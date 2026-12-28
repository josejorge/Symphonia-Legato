// File: SyncSettingsViewModel.cs
// Description: View model for the Cloud Sync Settings dialog — folder selection and push/pull actions over ScoreSyncService.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-02
// Last edit date: 2026-12-28
// Version: 1.2.0

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SymphoniaLegato.Desktop.Services;
using SymphoniaLegato.ImportExport;

namespace SymphoniaLegato.Desktop.ViewModels;

public sealed partial class SyncSettingsViewModel : ViewModelBase
{
    private readonly ScoreSyncService _sync;
    private readonly ILogger<SyncSettingsViewModel> _logger;
    private readonly AppSettingsService _settings;
    private bool _loading;

    [ObservableProperty] private string _syncFolder = string.Empty;
    [ObservableProperty] private string _statusText = "No sync folder configured";
    [ObservableProperty] private bool   _isBusy;

    /// <summary>Supplies the file of the open score, or null if it was never saved.</summary>
    public Func<string?>? CurrentScorePath { get; set; }

    public ObservableCollection<SyncedScoreInfo> RemoteScores { get; } = [];
    public event EventHandler? CloseRequested;
    public event EventHandler? BrowseSyncFolderRequested;
    public event EventHandler<string>? PullScoreRequested; // payload: remote path

    public SyncSettingsViewModel(ScoreSyncService sync, ILogger<SyncSettingsViewModel> logger, AppSettingsService settings)
    {
        _sync     = sync;
        _logger   = logger;
        _settings = settings;

        _loading = true;
        if (!string.IsNullOrWhiteSpace(_settings.Current.SyncFolder))
        {
            SyncFolder = _settings.Current.SyncFolder;
            StatusText = "Sync folder restored from last session";
        }
        _loading = false;
    }

    partial void OnSyncFolderChanged(string value)
    {
        if (_loading) return;
        _settings.Current.SyncFolder = value;
        _settings.Save();
    }

    [RelayCommand]
    private void BrowseSyncFolder() => BrowseSyncFolderRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void RefreshRemoteList()
    {
        RemoteScores.Clear();
        if (string.IsNullOrWhiteSpace(SyncFolder)) return;

        foreach (var info in _sync.ListRemoteScores(SyncFolder))
            RemoteScores.Add(info);

        StatusText = RemoteScores.Count == 0
            ? "No .enscore files found in sync folder"
            : $"{RemoteScores.Count} score(s) in sync folder";
    }

    [RelayCommand]
    private async Task PushCurrentScoreAsync()
    {
        if (string.IsNullOrWhiteSpace(SyncFolder)) { StatusText = "Choose a sync folder first"; return; }
        if (CurrentScorePath?.Invoke() is not { } localPath) { StatusText = "Save the score first"; return; }

        IsBusy = true;
        try
        {
            var result = await _sync.PushAsync(localPath, SyncFolder);
            StatusText = !result.Success ? $"Error: {result.Message}"
                : result.Message is { Length: > 0 } note ? note : $"Pushed: {result.Path}";
            RefreshRemoteList();
        }
        catch (Exception ex)
        {
            StatusText = $"Push failed: {ex.Message}";
            _logger.LogError(ex, "Push failed");
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void PullSelected(SyncedScoreInfo? info)
    {
        if (info is null) return;
        PullScoreRequested?.Invoke(this, info.RemotePath);
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
