// File: IPlaybackEngine.cs
// Description: Playback engine contract, decoupling the app from the MIDI/audio implementation, plus playback position/note-played event args.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.3.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Core.Interfaces;

public enum PlaybackState { Stopped, Playing, Paused }

/// <summary>How prominent a metronome click is.</summary>
public enum ClickKind { Downbeat, Beat, Subdivision }

/// <summary>Playback engine contract — decouple from MIDI/audio implementation.</summary>
public interface IPlaybackEngine : IAsyncDisposable
{
    PlaybackState State { get; }
    TimeSpan Position { get; }
    TimeSpan Duration { get; }
    double TempoMultiplier { get; set; }  // 0.25–4.0
    /// <summary>Measures to play over and over, or null to play to the end. Can be changed
    /// while playing: the music goes on from where it is, or from the start of the new range
    /// if it is outside.</summary>
    LoopRange? Loop { get; set; }

    /// <summary>When true, an audible click sounds on every beat during playback.</summary>
    bool MetronomeEnabled { get; set; }
    /// <summary>When true, one bar of clicks plays before playback starts, and before every round of a loop.</summary>
    bool CountInEnabled { get; set; }

    event EventHandler<PlaybackPositionChangedEventArgs>? PositionChanged;
    event EventHandler<NotePlayedEventArgs>? NotePlayed;
    event EventHandler? PlaybackEnded;

    Task LoadScoreAsync(Score score, CancellationToken ct = default);
    Task PlayAsync(CancellationToken ct = default);
    Task PauseAsync();
    Task StopAsync();
    Task SeekAsync(TimeSpan position);

    void SetStaffVolume(Guid staffId, int volume);
    void SetStaffPan(Guid staffId, int pan);
    void SetStaffMuted(Guid staffId, bool muted);
    void SetStaffSolo(Guid staffId, bool solo);

    /// <summary>Selects the MIDI output device by name for all future playback/preview.
    /// Pass null to fall back to the system default (first available device). Closes and
    /// reopens the device on next use if one is already open.</summary>
    void SetOutputDevice(string? deviceName);

    /// <summary>Plays a single note for audition (e.g. piano keyboard click).</summary>
    Task PreviewNoteAsync(Pitch pitch, int velocity = 80, int durationMs = 300);

    /// <summary>Opens and wakes the sound device ahead of time, so the first note is not lost.</summary>
    Task PrepareAsync();

    /// <summary>Sounds one metronome click now. Safe to call from any thread.</summary>
    Task PlayClickAsync(ClickKind kind);
}

public sealed class PlaybackPositionChangedEventArgs(TimeSpan position, int currentMeasure, int currentBeat)
    : EventArgs
{
    public TimeSpan Position { get; } = position;
    public int CurrentMeasure { get; } = currentMeasure;
    public int CurrentBeat { get; } = currentBeat;
}

public sealed class NotePlayedEventArgs(Pitch pitch, Guid staffId, int velocity) : EventArgs
{
    public Pitch Pitch { get; } = pitch;
    public Guid StaffId { get; } = staffId;
    public int Velocity { get; } = velocity;
}
