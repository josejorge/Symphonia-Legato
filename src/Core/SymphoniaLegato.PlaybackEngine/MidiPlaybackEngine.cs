// File: MidiPlaybackEngine.cs
// Description: IPlaybackEngine implementation — converts a Score to a MidiFile and plays it via the system MIDI output device.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 4.0.0

using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Melanchall.DryWetMidi.Multimedia;
using Microsoft.Extensions.Logging;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.PlaybackEngine;

/// <summary>
/// MIDI-based playback engine using DryWetMidi.
/// Converts a <see cref="Score"/> to a MidiFile and plays it via the system output device.
/// </summary>
public sealed class MidiPlaybackEngine : IPlaybackEngine
{
    private readonly ILogger<MidiPlaybackEngine> _logger;
    private readonly ScoreToMidiConverter _converter;

    private Playback? _playback;
    private OutputDevice? _outputDevice;
    private string? _preferredDeviceName;
    private MidiFile? _midiFile;
    private Score? _score;
    private System.Timers.Timer? _positionTimer;

    public PlaybackState State { get; private set; } = PlaybackState.Stopped;
    /// <summary>Length of the count-in at the start of the loaded file. Callers only ever
    /// see score time: zero is the first note, and the count-in is reported as zero.</summary>
    private TimeSpan _countIn = TimeSpan.Zero;

    public TimeSpan Position
    {
        get
        {
            if (_playback?.GetCurrentTime(TimeSpanType.Metric) is not MetricTimeSpan metric) return TimeSpan.Zero;
            var time = (TimeSpan)metric - _countIn;
            // At the very end of a round the next one is about to begin.
            if (time < TimeSpan.Zero || (_loop is not null && time >= _length)) time = TimeSpan.Zero;
            return _offset + time;
        }
    }
    public TimeSpan Duration { get; private set; }

    private double _tempoMultiplier = 1.0;
    /// <summary>Playback speed; takes effect immediately.</summary>
    public double TempoMultiplier
    {
        get => _tempoMultiplier;
        set { _tempoMultiplier = value; if (_playback is not null) _playback.Speed = value; }
    }

    /// <summary>Where the loaded file begins in the piece, and how long it is without its
    /// count-in. While looping, the file holds nothing but the looped measures.</summary>
    private TimeSpan _offset, _length;

    private LoopRange? _loop;
    public LoopRange? Loop
    {
        get => _loop;
        set
        {
            if (value == _loop) return;
            var (position, state) = (Position, State);
            _loop = value;
            if (_score is null) return;
            BuildFile();
            if (_playback is null) return;
            DisposePlayback();
            _pendingSeek = position;
            State = PlaybackState.Stopped;
            if (state == PlaybackState.Playing) _ = PlayAsync();
            else StopPositionTimer(); // paused: Play builds it again from this position
        }
    }
    public bool MetronomeEnabled { get; set; }
    public bool CountInEnabled { get; set; }

    /// <summary>The measures as they will be played, repeats included.</summary>
    private PlaybackOrder? _order;

    private TimeSpan _pendingSeek = TimeSpan.Zero;  // place in the piece; start position applied when (re)building playback

    public event EventHandler<PlaybackPositionChangedEventArgs>? PositionChanged;
    public event EventHandler<NotePlayedEventArgs>? NotePlayed;
    public event EventHandler? PlaybackEnded;

    public MidiPlaybackEngine(ILogger<MidiPlaybackEngine> logger, ScoreToMidiConverter converter)
    {
        _logger = logger;
        _converter = converter;
    }

    public async Task LoadScoreAsync(Score score, CancellationToken ct = default)
    {
        await StopAsync();
        _score = score;
        BuildFile();
        _logger.LogInformation("Score loaded for playback. Duration: {Duration}", Duration);
    }

    private void BuildFile()
    {
        var score = _score!;
        _order = PlaybackOrder.Of(score);
        var section = _loop is { } range ? _order.Section(range) : null;
        // Bake the metronome track — and, when enabled, a one-bar count-in prefix —
        // into the MIDI itself, so both are sample-accurate rather than fired from a
        // (jittery) UI timer / Task.Delay loop. See docs/BUGS.md.
        _midiFile = _converter.Convert(score, MetronomeEnabled, CountInEnabled, section);
        _countIn = CountInEnabled ? ScoreToMidiConverter.ComputeCountInDuration(score,
            section is { } s ? _order.StepAt(s.Start)?.Meter : null) : TimeSpan.Zero;
        _length = (TimeSpan)_midiFile.GetDuration<MetricTimeSpan>() - _countIn;
        _offset = TimeSpan.FromMinutes((section?.Start ?? 0) / TicksPerQuarter / Math.Max(1, score.InitialTempo));
        Duration = _length;
    }

    public Task PlayAsync(CancellationToken ct = default)
    {
        if (_midiFile is null) return Task.CompletedTask;

        EnsureOutputDevice();

        if (State == PlaybackState.Paused && _playback is not null)
        {
            _playback.Start();
            State = PlaybackState.Playing;
            StartPositionTimer();
            return Task.CompletedTask;
        }

        DisposePlayback();

        // With no MIDI device the piece still runs, silently, so the cursor moves and
        // playback ends normally instead of being stuck in the Playing state.
        _playback = _outputDevice is not null ? _midiFile.GetPlayback(_outputDevice) : _midiFile.GetPlayback();

        _playback.Speed = TempoMultiplier;
        _playback.Loop = _loop is not null;
        _playback.Finished += OnPlaybackFinished;
        _playback.EventPlayed += OnEventPlayed;

        // From the top, the count-in plays first; "play from here" gets it only at the top.
        if (InFile(_pendingSeek) is { } start) _playback.MoveToTime((MetricTimeSpan)start);

        _playback.Start();
        State = PlaybackState.Playing;
        StartPositionTimer();
        _logger.LogInformation("Playback started");
        return Task.CompletedTask;
    }

    public Task PauseAsync()
    {
        _playback?.Stop();
        State = PlaybackState.Paused;
        StopPositionTimer();
        _logger.LogDebug("Playback paused at {Position}", Position);
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        DisposePlayback();
        State = PlaybackState.Stopped;
        StopPositionTimer();
        _pendingSeek = TimeSpan.Zero;
        return Task.CompletedTask;
    }

    public Task SeekAsync(TimeSpan position)
    {
        // Remember the position so it is applied when playback is (re)built,
        // and apply it live if playback already exists.
        _pendingSeek = position;
        _playback?.MoveToTime((MetricTimeSpan)(InFile(position) ?? _countIn));
        return Task.CompletedTask;
    }

    /// <summary>Time in the loaded file of a place in the piece; null for its start, which is
    /// also where a place outside the looped measures leads.</summary>
    private TimeSpan? InFile(TimeSpan position)
    {
        var time = position - _offset;
        return time > TimeSpan.Zero && time < _length ? time + _countIn : null;
    }

    // ── Mixer ────────────────────────────────────────────────────────

    public void SetStaffVolume(Guid staffId, int volume) => UpdateMixer(staffId, s => s.Volume = volume);
    public void SetStaffPan(Guid staffId, int pan)       => UpdateMixer(staffId, s => s.Pan = pan);
    public void SetStaffMuted(Guid staffId, bool muted)  => UpdateMixer(staffId, s => s.IsMuted = muted);
    public void SetStaffSolo(Guid staffId, bool solo)    => UpdateMixer(staffId, s => s.IsSolo = solo);

    /// <summary>Changes a staff and, during playback, sends the new levels straight away.
    /// Every staff is refreshed because one solo changes what all the others should do.
    /// (A staff that was already muted when Play was pressed has silent notes in the file,
    /// so un-muting it is heard from the next Play.)</summary>
    private void UpdateMixer(Guid staffId, Action<Staff> change)
    {
        var staves = _score?.Parts.SelectMany(p => p.Staves).ToList();
        if (staves?.FirstOrDefault(s => s.Id == staffId) is not { } staff) return;
        change(staff);
        if (_outputDevice is null || _playback is null) return;

        bool anySolo = staves.Any(s => s.IsSolo);
        for (int i = 0; i < staves.Count; i++)
        {
            bool silent = staves[i].IsMuted || (anySolo && !staves[i].IsSolo);
            SendControl(ScoreToMidiConverter.ChannelFor(i), VolumeControl, silent ? 0 : staves[i].Volume);
            SendControl(ScoreToMidiConverter.ChannelFor(i), PanControl, staves[i].Pan);
        }
    }

    private const int VolumeControl = 7, PanControl = 10;

    private void SendControl(int channel, int control, int value) => _outputDevice!.SendEvent(
        new ControlChangeEvent((SevenBitNumber)(byte)control, (SevenBitNumber)(byte)Math.Clamp(value, 0, 127))
            { Channel = (FourBitNumber)(byte)channel });

    public async Task PreviewNoteAsync(Pitch pitch, int velocity = 80, int durationMs = 300)
    {
        EnsureOutputDevice();
        if (_outputDevice is null) return;
        try
        {
            var noteNumber = (SevenBitNumber)(byte)pitch.MidiNumber;
            var vel = (SevenBitNumber)(byte)velocity;
            _outputDevice.SendEvent(new NoteOnEvent(noteNumber, vel));
            await Task.Delay(durationMs);
            _outputDevice.SendEvent(new NoteOffEvent(noteNumber, (SevenBitNumber)(byte)0));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Preview note failed");
        }
    }

    public Task PrepareAsync() => Task.Run(EnsureOutputDevice);

    private const int PercussionChannel = 9;
    /// <summary>Clicks between the beats are softer than the beats themselves.</summary>
    private const int SubdivisionVelocity = 45;
    private const int ClickMs = 40;

    public async Task PlayClickAsync(ClickKind kind)
    {
        EnsureOutputDevice();
        if (_outputDevice is not { } device) return;
        var (sound, velocity) = kind switch
        {
            ClickKind.Downbeat => (ScoreToMidiConverter.HighWoodBlock, ScoreToMidiConverter.AccentVelocity),
            ClickKind.Beat     => (ScoreToMidiConverter.LowWoodBlock, ScoreToMidiConverter.ClickVelocity),
            _                  => (ScoreToMidiConverter.LowWoodBlock, SubdivisionVelocity)
        };
        try
        {
            var (note, channel) = ((SevenBitNumber)(byte)sound, (FourBitNumber)(byte)PercussionChannel);
            device.SendEvent(new NoteOnEvent(note, (SevenBitNumber)(byte)velocity) { Channel = channel });
            await Task.Delay(ClickMs);
            device.SendEvent(new NoteOffEvent(note, (SevenBitNumber)(byte)0) { Channel = channel });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Metronome click failed");
        }
    }

    // The metronome clicks from a timer thread while the UI thread may be playing a note.
    private readonly object _deviceLock = new();

    /// <summary>
    /// Lazily opens <see cref="_preferredDeviceName"/> if set, otherwise the system's
    /// first MIDI output device (index 0 — the Microsoft GS Wavetable Synth on Windows).
    /// Shared by playback and the piano-keyboard preview so both produce sound. Safe to
    /// call repeatedly.
    /// </summary>
    private void EnsureOutputDevice()
    {
        if (_outputDevice is not null) return;
        lock (_deviceLock) OpenOutputDevice();
    }

    private void OpenOutputDevice()
    {
        if (_outputDevice is not null) return; // another thread opened it while we waited
        OpenPreferredOrDefaultDevice();
        try { WakeDevice(); }
        catch (Exception ex) { _logger.LogWarning(ex, "Could not wake the MIDI output device"); }
    }

    /// <summary>
    /// Plays one inaudible note. Windows' synthesizer only starts its audio stream on the
    /// first note and fades it in, so that note is nearly silent (measured: about 5% of
    /// normal volume). Merely opening the device beforehand does not help.
    /// </summary>
    private void WakeDevice()
    {
        const byte middleC = 60, inaudible = 1;
        _outputDevice?.SendEvent(new NoteOnEvent((SevenBitNumber)middleC, (SevenBitNumber)inaudible));
        _outputDevice?.SendEvent(new NoteOffEvent((SevenBitNumber)middleC, (SevenBitNumber)(byte)0));
    }

    private void OpenPreferredOrDefaultDevice()
    {
        try
        {
            _outputDevice = _preferredDeviceName is not null
                ? OutputDevice.GetByName(_preferredDeviceName)
                : OutputDevice.GetByIndex(0);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Preferred MIDI output device '{Device}' unavailable — " +
                "falling back to the system default", _preferredDeviceName);
            try { _outputDevice = OutputDevice.GetByIndex(0); }
            catch (Exception ex2)
            {
                _logger.LogWarning(ex2, "No MIDI output device available — playback will be silent");
            }
        }
    }

    public void SetOutputDevice(string? deviceName)
    {
        lock (_deviceLock) // PrepareAsync may be opening it on another thread
        {
            _preferredDeviceName = deviceName;
            // Close the currently-open device so the next EnsureOutputDevice() call reopens
            // with the new preference — cheap, and simpler than migrating live playback state.
            _outputDevice?.Dispose();
            _outputDevice = null;
        }
    }

    // ── Position reporting ───────────────────────────────────────────

    private void StartPositionTimer()
    {
        _positionTimer ??= new System.Timers.Timer(50) { AutoReset = true };
        _positionTimer.Elapsed -= OnPositionTimer;
        _positionTimer.Elapsed += OnPositionTimer;
        _positionTimer.Start();
    }

    private void StopPositionTimer() => _positionTimer?.Stop();

    private void OnPositionTimer(object? sender, System.Timers.ElapsedEventArgs e)
    {
        if (State != PlaybackState.Playing) return;
        var pos = Position;
        var (measure, beat) = ComputeMeasureBeat(pos);
        // (Both the per-beat metronome click and the count-in are baked into the MIDI
        //  in LoadScoreAsync — no timer- or Task.Delay-driven clicks here at all.)
        PositionChanged?.Invoke(this, new PlaybackPositionChangedEventArgs(pos, measure, beat));
    }

    /// <summary>Maps an elapsed playback time to (measure number, beat) using the score's tempo.</summary>
    private (int measure, int beat) ComputeMeasureBeat(TimeSpan pos)
    {
        if (_score is null || _order is not { Steps.Count: > 0 } order) return (1, 1);
        double tick = pos.TotalSeconds * Math.Max(1, _score.InitialTempo) / 60.0 * TicksPerQuarter;
        if (order.StepAt(tick) is not { } step) return (order.Steps[^1].MeasureNumber, 1);
        int ticksPerBeat = Math.Max(1, step.Length / Math.Max(1, step.Meter.Numerator));
        return (step.MeasureNumber, (int)((tick - step.PlayedStart) / ticksPerBeat) + 1);
    }

    private const double TicksPerQuarter = 1024.0;

    private void OnPlaybackFinished(object? sender, EventArgs e)
    {
        State = PlaybackState.Stopped;
        StopPositionTimer();
        PlaybackEnded?.Invoke(this, EventArgs.Empty);
    }

    private void OnEventPlayed(object? sender, MidiEventPlayedEventArgs e)
    {
        if (e.Event is NoteOnEvent noteOn && noteOn.Velocity > 0 && _score is not null)
        {
            var pitch = Pitch.FromMidi(noteOn.NoteNumber);
            NotePlayed?.Invoke(this, new NotePlayedEventArgs(pitch, Guid.Empty, noteOn.Velocity));
        }
    }

    private void DisposePlayback()
    {
        if (_playback is null) return;
        _playback.Stop();
        _playback.Finished -= OnPlaybackFinished;
        _playback.EventPlayed -= OnEventPlayed;
        _playback.Dispose();
        _playback = null;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _positionTimer?.Dispose();
        _outputDevice?.Dispose();
    }
}
