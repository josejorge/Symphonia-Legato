// File: GitHistoryViewModel.cs
// Description: View model for the Git History panel — lists and restores per-score commit history via ScoreVersionControl.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-02
// Last edit date: 2026-12-28
// Version: 1.1.0

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SymphoniaLegato.GitIntegration;

namespace SymphoniaLegato.Desktop.ViewModels;

public sealed partial class GitHistoryViewModel : ViewModelBase
{
    private readonly ScoreVersionControl _vcs;

    [ObservableProperty] private bool _isInitialized;
    [ObservableProperty] private string _repoPath = string.Empty;
    [ObservableProperty] private string _commitMessage = string.Empty;
    [ObservableProperty] private CommitInfo? _selectedCommit;
    [ObservableProperty] private string _statusText = "Save the score to use version history";
    [ObservableProperty] private bool _hasUncommittedChanges;

    public ObservableCollection<CommitInfo> History { get; } = [];

    public GitHistoryViewModel(ScoreVersionControl vcs) => _vcs = vcs;

    [RelayCommand]
    private void OpenRepository(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            _vcs.Open(path);
            RepoPath = path;
            IsInitialized = true;
            StatusText = $"Repository: {Path.GetFileName(path)}";
            Refresh();
        }
        catch (Exception ex)
        {
            StatusText = $"Error: {ex.Message}";
        }
    }

    [RelayCommand]
    private void Commit()
    {
        if (!IsInitialized || string.IsNullOrWhiteSpace(CommitMessage)) return;

        try
        {
            _vcs.Commit(CommitMessage, filePath: _scorePath);
            CommitMessage = string.Empty;
            StatusText = "Committed successfully";
            Refresh();
        }
        catch (Exception ex)
        {
            StatusText = $"Commit failed: {ex.Message}";
        }
    }

    /// <summary>Puts the open score file back to the selected commit and reloads it. The
    /// history itself is untouched: committing afterwards records the restored version.</summary>
    [RelayCommand]
    private void Restore()
    {
        if (SelectedCommit is null || !IsInitialized || _scorePath is null) return;

        try
        {
            string sha = SelectedCommit.Sha;
            _vcs.RestoreFile(sha, _scorePath);
            Refresh();
            StatusText = $"Restored version {sha}";
            ScoreRestored?.Invoke(this, _scorePath);
        }
        catch (Exception ex)
        {
            StatusText = $"Restore failed: {ex.Message}";
        }
    }

    private string? _scorePath;

    /// <summary>Raised with the file path after a restore, so the editor can reload it.</summary>
    public event EventHandler<string>? ScoreRestored;

    /// <summary>Tells the panel which file is open; opens its repository if it has one.
    /// Never creates a repository on its own.</summary>
    public void SetScorePath(string path)
    {
        _scorePath = path;
        CanStartTracking = false;
        if (ScoreVersionControl.FindRepository(path) is { } root) OpenRepository(root);
        else
        {
            IsInitialized = false;
            History.Clear();
            HasUncommittedChanges = false;
            CanStartTracking = true;
            StatusText = "This folder is not tracked yet";
        }
    }

    [ObservableProperty] private bool _canStartTracking;

    /// <summary>Starts version control in the folder of the open score.</summary>
    [RelayCommand]
    private void StartTracking()
    {
        if (_scorePath is null || Path.GetDirectoryName(_scorePath) is not { } folder) return;
        OpenRepository(folder);
        CanStartTracking = !IsInitialized;
    }

    [RelayCommand]
    private void Refresh()
    {
        if (!IsInitialized) return;

        History.Clear();
        foreach (var commit in _vcs.GetHistory(100))
            History.Add(commit);

        HasUncommittedChanges = _vcs.HasChanges(_scorePath);
    }
}
