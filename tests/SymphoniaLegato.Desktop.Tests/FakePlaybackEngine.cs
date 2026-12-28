// File: FakePlaybackEngine.cs
// Description: Silent IPlaybackEngine that records calls, so UI tests never open a real MIDI device.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Desktop.Tests;

/// <summary>Records what the UI asked for; tests raise engine events by hand.</summary>
public sealed class FakePlaybackEngine : IPlaybackEngine
{
    public List<Pitch> Previewed { get; } = [];
    public Score? Loaded { get; private set; }
    public TimeSpan? LastSeek { get; private set; }
    public int StopCount { get; private set; }

    public PlaybackState State { get; private set; } = PlaybackState.Stopped;
    public TimeSpan Position { get; private set; }
    public TimeSpan Duration => TimeSpan.FromSeconds(10);
    public double TempoMultiplier { get; set; } = 1;
    public bool IsLooping { get; set; }
    public TimeSpan LoopStart { get; set; }
    public TimeSpan LoopEnd { get; set; }
    public bool MetronomeEnabled { get; set; }
    public bool CountInEnabled { get; set; }

    public event EventHandler<PlaybackPositionChangedEventArgs>? PositionChanged;
    public event EventHandler<NotePlayedEventArgs>? NotePlayed;
    public event EventHandler? PlaybackEnded;

    /// <summary>Simulates the engine's position timer.</summary>
    public void RaisePosition(TimeSpan t) => PositionChanged?.Invoke(this, new(t, 1, 1));
    public void RaiseNote(Pitch p) => NotePlayed?.Invoke(this, new(p, Guid.Empty, 80));
    public void RaiseEnded() { State = PlaybackState.Stopped; PlaybackEnded?.Invoke(this, EventArgs.Empty); }

    public Task LoadScoreAsync(Score score, CancellationToken ct = default) { Loaded = score; State = PlaybackState.Stopped; return Task.CompletedTask; }
    public Task PlayAsync(CancellationToken ct = default) { State = PlaybackState.Playing; return Task.CompletedTask; }
    public Task PauseAsync() { State = PlaybackState.Paused; return Task.CompletedTask; }
    public Task StopAsync() { StopCount++; State = PlaybackState.Stopped; return Task.CompletedTask; }
    public Task SeekAsync(TimeSpan position) { LastSeek = position; Position = position; return Task.CompletedTask; }
    public void SetStaffVolume(Guid staffId, int volume) { }
    public void SetStaffPan(Guid staffId, int pan) { }
    public void SetStaffMuted(Guid staffId, bool muted) { }
    public void SetStaffSolo(Guid staffId, bool solo) { }
    public void SetOutputDevice(string? deviceName) { }
    public Task PreviewNoteAsync(Pitch pitch, int velocity = 80, int durationMs = 300) { Previewed.Add(pitch); return Task.CompletedTask; }
    public Task PrepareAsync() => Task.CompletedTask;
    public System.Collections.Concurrent.ConcurrentQueue<ClickKind> Clicks { get; } = new();
    public Task PlayClickAsync(ClickKind kind) { Clicks.Enqueue(kind); return Task.CompletedTask; }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
