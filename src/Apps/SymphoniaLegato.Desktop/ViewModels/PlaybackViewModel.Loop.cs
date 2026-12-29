// File: PlaybackViewModel.Loop.cs
// Description: Playing a few measures over and over: which measures, and keeping them valid while the score changes.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using CommunityToolkit.Mvvm.ComponentModel;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Desktop.ViewModels;

public sealed partial class PlaybackViewModel
{
    [ObservableProperty] private int _loopFirst = 1;
    [ObservableProperty] private int _loopLast = 1;
    [ObservableProperty] private int _measureCount = 1;

    /// <summary>Measures of the notes selected on the sheet, or null. Set by MainWindowViewModel.</summary>
    public Func<LoopRange?>? SelectedMeasures { get; set; }

    /// <summary>What is being looped, or null.</summary>
    public LoopRange? Loop { get; private set; }

    /// <summary>The user has chosen measures for this score, so they are kept for next time.</summary>
    private bool _hasRange;
    /// <summary>Several values are being set together; only the result counts.</summary>
    private bool _settingRange;

    partial void OnIsLoopingChanged(bool value)
    {
        if (value)
        {
            MeasureCount = CountMeasures();
            if (SelectedMeasures?.Invoke() is { } selected) SetRange(selected);
            else if (!_hasRange) SetRange(new LoopRange(1, LastMeasureWithMusic()));
            StartTick = 0; // begin with the first measure, not with the note selected last
        }
        ApplyLoop();
    }

    partial void OnLoopFirstChanged(int value)
    {
        if (!_settingRange) SetRange(new LoopRange(value, Math.Max(value, LoopLast)));
    }

    partial void OnLoopLastChanged(int value)
    {
        if (!_settingRange) SetRange(new LoopRange(Math.Min(value, LoopFirst), value));
    }

    private void SetRange(LoopRange range)
    {
        _settingRange = true;
        LoopFirst = Math.Clamp(range.First, 1, MeasureCount);
        LoopLast = Math.Clamp(range.Last, LoopFirst, MeasureCount);
        _settingRange = false;
        _hasRange = true;
        ApplyLoop();
    }

    private void ApplyLoop()
    {
        LoopRange? loop = IsLooping ? new LoopRange(LoopFirst, LoopLast) : null;
        if (loop == Loop) return;
        Loop = loop;
        _engine.Loop = loop;
        OnPropertyChanged(nameof(Loop));
    }

    /// <summary>Measures may have been added or removed.</summary>
    public void OnScoreChanged()
    {
        int count = CountMeasures();
        if (count == MeasureCount) return;
        bool had = _hasRange;
        // The number boxes must not cut the range down by themselves first.
        var range = new LoopRange(LoopFirst, LoopLast);
        MeasureCount = count;
        SetRange(range);
        _hasRange = had;
    }

    /// <summary>Another score: its measures have nothing to do with the old ones.</summary>
    public void OnScoreReplaced()
    {
        IsLooping = false;
        _hasRange = false;
        MeasureCount = CountMeasures();
    }

    private IEnumerable<Measure> Measures => ScoreProvider?.Invoke()?.Parts.SelectMany(p => p.Staves).SelectMany(s => s.Measures) ?? [];

    private int CountMeasures() => Measures.Select(m => m.Number).DefaultIfEmpty(1).Max();

    private int LastMeasureWithMusic()
    {
        int last = Measures.Where(m => m.Notes.Any(n => !n.IsRest)).Select(m => m.Number).DefaultIfEmpty(0).Max();
        return last > 0 ? last : CountMeasures();
    }
}
