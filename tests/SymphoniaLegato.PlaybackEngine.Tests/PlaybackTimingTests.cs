// File: PlaybackTimingTests.cs
// Description: Checks what is actually sounded: ties, bar offsets, count-in, channels, metronome clicks and the metronome engine.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using FluentAssertions;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Microsoft.Extensions.Logging.Abstractions;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.PlaybackEngine;
using Xunit;
using DomainNote = SymphoniaLegato.Core.Models.Note;
using DomainTimeSignature = SymphoniaLegato.Core.Models.TimeSignature;

namespace SymphoniaLegato.PlaybackEngine.Tests;

public sealed class PlaybackTimingTests
{
    private const int Quarter = 480; // MIDI ticks
    private const int ClickChannel = 9;
    private readonly ScoreToMidiConverter _converter = new(NullLogger<ScoreToMidiConverter>.Instance);

    private static DomainNote N(int midi, Duration? duration = null, bool tied = false) =>
        new() { Pitch = Pitch.FromMidi(midi), Duration = duration ?? Duration.Quarter, IsTiedTo = tied };

    private static Score OneStaff(params DomainNote[][] measures)
    {
        var score = new Score { InitialTempo = 60 };
        var staff = new Staff { Instrument = Instrument.GrandPiano };
        for (int i = 0; i < measures.Length; i++)
        {
            var m = new Measure { Number = i + 1, TimeSignature = DomainTimeSignature.Common };
            foreach (var n in measures[i]) m.AddNote(n);
            staff.Measures.Add(m);
        }
        var part = new Part { Name = "Piano" };
        part.Staves.Add(staff);
        score.Parts.Add(part);
        return score;
    }

    private static List<(long Time, long Length, int Pitch)> Heard(MidiFile file, bool clicks = false) =>
        file.GetNotes().Where(n => n.Channel == ClickChannel == clicks)
            .Select(n => (n.Time, n.Length, (int)n.NoteNumber)).OrderBy(n => n.Time).ToList();

    [Fact]
    public void TiedNotes_SoundAsOneLongNote_AcrossTheBarLine()
    {
        var score = OneStaff([N(60, Duration.Whole, tied: true)], [N(60), N(62)]);
        Heard(_converter.Convert(score)).Should().Equal((0, 5 * Quarter, 60), (5 * Quarter, Quarter, 62));
    }

    [Fact]
    public void RepeatedNotes_WithoutATie_AreStruckTwice()
    {
        Heard(_converter.Convert(OneStaff([N(60), N(60)]))).Should().Equal((0, Quarter, 60), (Quarter, Quarter, 60));
    }

    [Fact]
    public void TiedChord_HoldsOnlyTheCommonPitches()
    {
        var a = N(60, tied: true); a.ChordNotes.Add(Pitch.FromMidi(64));
        var b = N(60);             b.ChordNotes.Add(Pitch.FromMidi(67));
        Heard(_converter.Convert(OneStaff([a, b]))).Should().BeEquivalentTo(new[]
            { (0L, 2L * Quarter, 60), (0L, (long)Quarter, 64), ((long)Quarter, (long)Quarter, 67) });
    }

    [Fact]
    public void UnfinishedMeasure_StillLastsItsFullLength()
    {
        Heard(_converter.Convert(OneStaff([N(60)], [N(62)])))[1].Time.Should().Be(4 * Quarter);
    }

    [Fact]
    public void CountIn_PlaysOneBarOfClicks_AtTheScoreTempo_ThenTheMusic()
    {
        var score = OneStaff([N(60)]);
        var file = _converter.Convert(score, includeCountIn: true);

        Heard(file, clicks: true).Select(n => n.Time).Should().Equal(0, Quarter, 2 * Quarter, 3 * Quarter);
        Heard(file).Should().Equal((4 * Quarter, Quarter, 60));
        file.GetTempoMap().GetTempoAtTime(new MidiTimeSpan(0)).BeatsPerMinute.Should().BeApproximately(60, 0.01);
        ScoreToMidiConverter.ComputeCountInDuration(score).Should().BeCloseTo(TimeSpan.FromSeconds(4), TimeSpan.FromMilliseconds(5));
    }

    [Fact]
    public void Metronome_ClicksOnEveryBeat()
    {
        Heard(_converter.Convert(OneStaff([N(60)], [N(62)]), includeMetronome: true), clicks: true).Should().HaveCount(8);
    }

    [Fact]
    public void ManyStaves_AllSound_AndNoneUsesThePercussionChannel()
    {
        var score = OneStaff([N(60)]);
        for (int i = 1; i < 20; i++) score.Parts.Add(OneStaff([N(60 + i)]).Parts[0]);
        Heard(_converter.Convert(score)).Should().HaveCount(20);
        Enumerable.Range(0, 20).Select(ScoreToMidiConverter.ChannelFor).Should().NotContain(ClickChannel).And.OnlyContain(c => c >= 0 && c < 16);
    }

    [Fact]
    public void MetronomeEngine_AccentsOnlyTheFirstBeat()
    {
        using var engine = new MetronomeEngine { BPM = 400, BeatsPerMeasure = 3 };
        var beats = new List<(int Beat, bool Accent)>();
        using var enough = new ManualResetEventSlim();
        engine.Beat += (_, e) => { lock (beats) { beats.Add((e.Beat, e.IsAccent)); if (beats.Count == 4) enough.Set(); } };
        engine.Start();
        enough.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
        engine.Stop();
        lock (beats) beats.Take(4).Should().Equal((1, true), (2, false), (3, false), (1, true));
    }

    /// <summary>Drives the real engine. The staff is muted, so nothing is audible, and it
    /// also works on machines without a MIDI device.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RealEngine_PlaysToTheEnd_AndReportsScoreTime(bool countIn)
    {
        var score = OneStaff([N(60), N(62), N(64), N(65)]);
        score.InitialTempo = 400; // the four beats last 0.6 s
        score.Parts[0].Staves[0].IsMuted = true;
        await using var engine = new MidiPlaybackEngine(NullLogger<MidiPlaybackEngine>.Instance, _converter) { CountInEnabled = countIn };
        var ended = new TaskCompletionSource();
        var positions = new System.Collections.Concurrent.ConcurrentQueue<TimeSpan>();
        engine.PlaybackEnded += (_, _) => ended.TrySetResult();
        engine.PositionChanged += (_, e) => positions.Enqueue(e.Position);

        await engine.LoadScoreAsync(score);
        engine.Duration.TotalSeconds.Should().BeApproximately(0.6, 0.05, "the count-in is not part of the score");
        await engine.PlayAsync();
        engine.State.Should().Be(PlaybackState.Playing);
        (await Task.WhenAny(ended.Task, Task.Delay(TimeSpan.FromSeconds(10)))).Should().Be(ended.Task, "playback must end by itself");

        engine.State.Should().Be(PlaybackState.Stopped);
        positions.Should().OnlyContain(p => p >= TimeSpan.Zero && p.TotalSeconds < 0.8);
    }
}
