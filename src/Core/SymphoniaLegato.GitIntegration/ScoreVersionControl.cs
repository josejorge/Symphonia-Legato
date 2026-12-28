// File: ScoreVersionControl.cs
// Description: LibGit2Sharp wrapper giving each score its own commit/restore version history, independent of the project's own repo history.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.1.0

using LibGit2Sharp;
using Microsoft.Extensions.Logging;

namespace SymphoniaLegato.GitIntegration;

/// <summary>
/// Git-based version control for .enscore projects.
/// Each saved score file lives inside a git repository;
/// this service wraps libgit2sharp to provide score-aware operations.
/// </summary>
public sealed class ScoreVersionControl : IDisposable
{
    private readonly ILogger<ScoreVersionControl> _logger;
    private Repository? _repo;

    public bool IsInitialized => _repo is not null;

    public ScoreVersionControl(ILogger<ScoreVersionControl> logger) => _logger = logger;

    /// <summary>Opens or initialises a git repository at <paramref name="repoPath"/>.</summary>
    public void Open(string repoPath)
    {
        _repo?.Dispose(); // switching scores must not leak the previous repository
        if (Repository.IsValid(repoPath))
        {
            _repo = new Repository(repoPath);
            _logger.LogInformation("Opened git repo at {Path}", repoPath);
        }
        else
        {
            Repository.Init(repoPath);
            _repo = new Repository(repoPath);
            _logger.LogInformation("Initialised new git repo at {Path}", repoPath);
        }
    }

    /// <summary>Working folder of the repository containing a file, or null if there is none.</summary>
    public static string? FindRepository(string filePath) =>
        Repository.Discover(Path.GetDirectoryName(Path.GetFullPath(filePath))) is { } gitDir
            ? new DirectoryInfo(gitDir).Parent?.FullName : null;

    /// <summary>True if the file (or, with null, anything) differs from the last commit.</summary>
    public bool HasChanges(string? filePath = null) => _repo is not null &&
        (filePath is null ? _repo.RetrieveStatus().IsDirty
            : _repo.RetrieveStatus(Relative(filePath)) is not (FileStatus.Unaltered or FileStatus.Ignored or FileStatus.Nonexistent));

    /// <summary>Writes a file's content from a commit into the working folder, without
    /// moving HEAD (a detached HEAD would strand every later commit).</summary>
    public void RestoreFile(string sha, string filePath)
    {
        if (_repo is null) throw new InvalidOperationException("Repository not open");
        var commit = _repo.Lookup<Commit>(sha) ?? throw new InvalidOperationException($"Commit {sha} not found");
        if (commit[Relative(filePath)]?.Target is not Blob blob)
            throw new InvalidOperationException("That version does not contain this score");
        using var source = blob.GetContentStream();
        using var target = File.Create(filePath);
        source.CopyTo(target);
        _logger.LogInformation("Restored file from commit {SHA}", sha);
    }

    /// <summary>Path relative to the repository root, with the forward slashes git expects.</summary>
    private string Relative(string filePath) =>
        Path.GetRelativePath(_repo!.Info.WorkingDirectory, Path.GetFullPath(filePath)).Replace('\\', '/');

    /// <summary>Stages all changes, or only <paramref name="filePath"/>, and creates a commit with <paramref name="message"/>.</summary>
    public void Commit(string message, string authorName = "Symphonia User", string authorEmail = "user@symphonia.local",
        string? filePath = null)
    {
        if (_repo is null) throw new InvalidOperationException("Repository not open");

        // Commit just the score when told which one: its folder may hold unrelated files.
        Commands.Stage(_repo, filePath is null ? "*" : Relative(filePath));

        var tip = _repo.Head.Tip?.Tree;
        if (_repo.Diff.Compare<TreeChanges>(tip, DiffTargets.Index).Count == 0)
        {
            _logger.LogDebug("Nothing to commit");
            return;
        }

        var sig = new Signature(authorName, authorEmail, DateTimeOffset.Now);
        _repo.Commit(message, sig, sig);
        _logger.LogInformation("Committed: {Message}", message);
    }

    /// <summary>Returns ordered list of recent commits (newest first).</summary>
    public IReadOnlyList<CommitInfo> GetHistory(int maxCount = 50)
    {
        if (_repo is null) return [];

        return _repo.Commits
            .QueryBy(new CommitFilter { SortBy = CommitSortStrategies.Time })
            .Take(maxCount)
            .Select(c => new CommitInfo
            {
                Sha     = c.Sha[..8],
                Message = c.Message.Trim(),
                Author  = c.Author.Name,
                When    = c.Author.When.LocalDateTime
            })
            .ToList();
    }

    /// <summary>Checks out a specific commit (detached HEAD), restoring score files.</summary>
    public void CheckoutCommit(string sha)
    {
        if (_repo is null) throw new InvalidOperationException("Repository not open");
        var commit = _repo.Lookup<Commit>(sha);
        Commands.Checkout(_repo, commit);
        _logger.LogInformation("Checked out commit {SHA}", sha[..8]);
    }

    /// <summary>Returns the branches in the repository.</summary>
    public IReadOnlyList<string> GetBranches() =>
        _repo?.Branches.Select(b => b.FriendlyName).ToList() ?? [];

    /// <summary>Creates a new branch at HEAD.</summary>
    public void CreateBranch(string branchName)
    {
        if (_repo is null) throw new InvalidOperationException("Repository not open");
        _repo.CreateBranch(branchName);
        _logger.LogInformation("Created branch: {Branch}", branchName);
    }

    public void Dispose()
    {
        _repo?.Dispose();
        _repo = null;
    }
}

public sealed class CommitInfo
{
    public string Sha { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string Author { get; init; } = string.Empty;
    public DateTime When { get; init; }
}
