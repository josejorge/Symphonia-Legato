// File: PianoKeyboardViewModel.Learning.cs
// Description: Learning mode of the on-screen piano: lights the keys to press, and can wait until the right ones are pressed.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

using CommunityToolkit.Mvvm.ComponentModel;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Desktop.ViewModels;

/// <summary>
/// Two ways to learn a piece. Following: the sheet plays and each key stays lit for as long as
/// its note lasts. Waiting: nothing moves until the lit keys have been pressed, while the app
/// plays the hand that is not being practised.
/// </summary>
public sealed partial class PianoKeyboardViewModel
{
    private const string EntryHint = "Click a key to write it in the highlighted measure. Shift+click adds it to the selected note's chord.";
    private const string FollowHint = "Press Play and follow the lit keys. Pale keys come next.";
    private const double TicksPerQuarter = 1024.0;
    private const int WrongKeyMs = 350, TapMs = 400;
    /// <summary>A key goes dark briefly before its note ends, so a repeated note shows as two.</summary>
    private const int ReleaseTicks = 160;

    [ObservableProperty] private bool _isLearning;
    [ObservableProperty] private bool _waitForMe;
    /// <summary>Index into <see cref="HandChoices"/>.</summary>
    [ObservableProperty] private int _handChoice;
    [ObservableProperty] private string _hint = EntryHint;

    public IReadOnlyList<string> HandChoices { get; } = ["Both hands", "Right hand", "Left hand"];

    // ── Links to the rest of the window, set by MainWindowViewModel ───

    public Func<Score?>? ScoreProvider { get; set; }
    /// <summary>Where to begin, in ticks on the paper.</summary>
    public Func<double>? StartTick { get; set; }
    /// <summary>Moves the cursor on the sheet to a position on the paper.</summary>
    public Action<double>? ShowPosition { get; set; }
    public Func<Task>? StopPlayback { get; set; }
    /// <summary>The measures being practised over and over, or null.</summary>
    public Func<LoopRange?>? Loop { get; set; }

    // ── What is being learned ─────────────────────────────────────────

    private PlaybackOrder? _order;
    private List<PerformedNote> _notes = [];
    private double _tempo = 120;
    /// <summary>The looped stretch in played ticks, or null.</summary>
    private (int Start, int End)? _section;

    private bool Practised(PerformedNote n) => HandChoice == 0 || n.Hand == (HandChoice == 1 ? Hand.Right : Hand.Left);

    /// <summary>Takes a fresh look at the score and makes sure every note has a key on screen.</summary>
    private void ReadScore()
    {
        if (ScoreProvider?.Invoke() is not { } score) { (_order, _notes) = (null, []); return; }
        _order = PlaybackOrder.Of(score);
        _notes = Performance.Of(score, _order);
        _section = Loop?.Invoke() is { } range ? _order.Section(range) : null;
        _tempo = Math.Max(1, score.InitialTempo);
        if (_notes.Count == 0) return;
        const int semitones = 12, maxOctaves = 8;
        int low = Math.Max(0, _notes.Min(n => n.Midi) / semitones - 1), high = _notes.Max(n => n.Midi) / semitones - 1;
        int end = Math.Max(high, StartOctave + OctaveCount - 1);
        StartOctave = Math.Min(low, StartOctave);
        OctaveCount = Math.Clamp(end - StartOctave + 1, 1, maxOctaves);
    }

    partial void OnIsLearningChanged(bool value)
    {
        if (!value) WaitForMe = false;
        ReadScore();
        Hint = value ? FollowHint : EntryHint;
        Light([], []);
    }

    partial void OnHandChoiceChanged(int value)
    {
        if (WaitForMe) BeginWaiting(_position);
    }

    /// <summary>Playback started: the sheet moves by itself now.</summary>
    public void OnPlaybackStarted()
    {
        WaitForMe = false;
        if (IsLearning) ReadScore();
    }

    public void OnPlaybackStopped()
    {
        if (!WaitForMe) Light([], []);
    }

    /// <summary>The score was edited: carry on from the same place with the new notes.</summary>
    public void OnScoreChanged()
    {
        if (WaitForMe) BeginWaiting(_position);
        else if (IsLearning) ReadScore();
    }

    /// <summary>The looped measures changed: practise from their beginning.</summary>
    public void OnLoopChanged()
    {
        if (IsLearning) ReadScore();
        if (WaitForMe) BeginWaiting(_section is { } s && (_position < s.Start || _position >= s.End) ? s.Start : _position);
    }

    /// <summary>A different score was opened.</summary>
    public void OnScoreReplaced()
    {
        WaitForMe = false;
        if (IsLearning) ReadScore();
        Light([], []);
    }

    // ── Following ─────────────────────────────────────────────────────

    private void Follow(TimeSpan time)
    {
        if (!IsLearning || WaitForMe) return;
        double tick = time.TotalSeconds * _tempo / 60 * TicksPerQuarter;
        var mine = _notes.Where(Practised).ToList();
        Light(mine.Where(n => tick >= n.Start && tick < n.End - Math.Min(ReleaseTicks, (n.End - n.Start) / 4)),
            NotesAt(mine, (mine.FirstOrDefault(n => n.Start > tick && InLoop(n.Start))
                ?? (_section is null ? null : mine.FirstOrDefault(n => InLoop(n.Start))))?.Start)); // round again
    }

    private static IEnumerable<PerformedNote> NotesAt(IEnumerable<PerformedNote> notes, int? start) => notes.Where(n => n.Start == start);

    private bool InLoop(int start) => _section is not { } s || (start >= s.Start && start < s.End);

    // ── Waiting ───────────────────────────────────────────────────────

    /// <summary>The moments at which the learner has to press something.</summary>
    private List<int> _steps = [];
    private int _step;
    private double _position; // played ticks
    private readonly HashSet<int> _pressed = [];
    private int _wrongKeys;
    private int _round = 1;
    private int _wrongLastRound;
    private CancellationTokenSource? _otherHand;

    partial void OnWaitForMeChanged(bool value)
    {
        _otherHand?.Cancel();
        if (value) _ = StartWaitingAsync();
        else
        {
            Hint = IsLearning ? FollowHint : EntryHint;
            Light([], []);
            ShowPosition?.Invoke(-1);
        }
    }

    private async Task StartWaitingAsync()
    {
        IsLearning = true;
        double start = StartTick?.Invoke() ?? 0; // stopping playback forgets it
        if (_engine.State != PlaybackState.Stopped && StopPlayback is { } stop) await stop();
        (_wrongKeys, _round) = (0, 1);
        ReadScore();
        BeginWaiting(_order?.ToPlayed(start) ?? 0);
    }

    /// <summary>Continues from a note clicked on the sheet.</summary>
    public void JumpTo(double writtenTick)
    {
        if (WaitForMe) BeginWaiting(_order?.ToPlayed(writtenTick) ?? 0);
    }

    private void BeginWaiting(double from)
    {
        ReadScore();
        _otherHand?.Cancel();
        _pressed.Clear();
        _steps = _notes.Where(Practised).Select(n => n.Start).Where(InLoop).Distinct().Order().ToList();
        _step = _steps.FindIndex(s => s >= from);
        if (_step < 0 && _section is not null && _steps.Count > 0) _step = 0;
        if (_step >= 0) { ShowStep(); return; }
        WaitForMe = false;
        Hint = _steps.Count == 0 ? "There are no notes to practise for this hand." : FollowHint;
    }

    private void ShowStep()
    {
        if (_order is not { } order) return;
        _position = _steps[_step];
        var wanted = NotesAt(_notes, _steps[_step]).Where(Practised).ToList();
        var left = wanted.Where(n => !_pressed.Contains(n.Midi)).ToList();
        int? following = _step + 1 < _steps.Count ? _steps[_step + 1] : _section is null ? null : _steps[0];
        var next = NotesAt(_notes, following).Where(Practised);
        Light(left, next);
        ShowPosition?.Invoke(order.ToWritten(_position));
        int measure = order.StepAt(_position)?.MeasureNumber ?? 1;
        string round = _round == 1 ? "" : $"Round {_round} ({WrongKeys(_wrongLastRound)} last time). ";
        Hint = $"{round}Measure {measure}, step {_step + 1} of {_steps.Count}: press {string.Join(" + ", left.Select(n => Pitch.FromMidi(n.Midi)))}";
    }

    /// <summary>The learner pressed a key while the music waits. Chords can be pressed one
    /// key at a time, because a mouse cannot do better.</summary>
    private void Press(PianoKey key)
    {
        int midi = key.Pitch.MidiNumber;
        _ = _engine.PreviewNoteAsync(key.Pitch, durationMs: TapMs);
        var wanted = NotesAt(_notes, _steps[_step]).Where(Practised).Select(n => n.Midi).ToHashSet();
        if (!wanted.Contains(midi))
        {
            _wrongKeys++;
            _ = FlashWrongAsync(key);
            return;
        }
        _pressed.Add(midi);
        if (!_pressed.IsSupersetOf(wanted)) { ShowStep(); return; }

        _pressed.Clear();
        int from = _steps[_step], to = ++_step < _steps.Count ? _steps[_step] : _section?.End ?? int.MaxValue;
        _otherHand?.Cancel();
        if (_step < _steps.Count) ShowStep();
        else if (_section is not null) // the loop begins again
        {
            (_wrongLastRound, _wrongKeys, _step) = (_wrongKeys, 0, 0);
            _round++;
            ShowStep();
        }
        else
        {
            WaitForMe = false;
            Hint = _wrongKeys == 0 ? "Finished, without a single wrong key. Bravo!" : $"Finished, with {WrongKeys(_wrongKeys)}.";
        }
        _ = PlayOtherHandAsync(from, to, (_otherHand = new CancellationTokenSource()).Token);
    }

    private static string WrongKeys(int count) => count switch { 0 => "no wrong keys", 1 => "1 wrong key", _ => $"{count} wrong keys" };

    private async Task FlashWrongAsync(PianoKey key)
    {
        key.IsWrong = true;
        KeyStateChanged?.Invoke(this, EventArgs.Empty);
        await Task.Delay(WrongKeyMs);
        key.IsWrong = false;
        KeyStateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Plays the hand that is not practised, in tempo, up to the next wait.</summary>
    private async Task PlayOtherHandAsync(int from, int to, CancellationToken stop)
    {
        double msPerTick = 60_000 / (_tempo * TicksPerQuarter * _engine.TempoMultiplier);
        double now = from;
        try
        {
            foreach (var note in _notes.Where(n => !Practised(n) && n.Start >= from && n.Start < to).ToList())
            {
                if (note.Start > now) await Task.Delay(TimeSpan.FromMilliseconds((note.Start - now) * msPerTick), stop);
                now = note.Start;
                _ = _engine.PreviewNoteAsync(Pitch.FromMidi(note.Midi), note.Velocity, (int)((note.End - note.Start) * msPerTick));
            }
        }
        catch (OperationCanceledException) { /* the learner was faster, or stopped */ }
    }

    // ── Lights ────────────────────────────────────────────────────────

    private void Light(IEnumerable<PerformedNote> now, IEnumerable<PerformedNote> next)
    {
        var (lit, coming) = (now.ToLookup(n => n.Midi), next.ToLookup(n => n.Midi));
        foreach (var key in Keys)
        {
            var (a, b) = (lit[key.Pitch.MidiNumber].FirstOrDefault(), coming[key.Pitch.MidiNumber].FirstOrDefault());
            key.Lit = a?.Hand ?? Hand.Unassigned;
            key.Next = b?.Hand ?? Hand.Unassigned;
            key.Finger = (a ?? b)?.Finger ?? 0;
        }
        KeyStateChanged?.Invoke(this, EventArgs.Empty);
    }
}
