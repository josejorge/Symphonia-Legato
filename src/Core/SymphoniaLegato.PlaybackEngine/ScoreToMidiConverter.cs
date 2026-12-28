// File: ScoreToMidiConverter.cs
// Description: Converts a Score domain object to a MidiFile — tick conversion, tempo, and the sample-accurate percussion click track.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 2.1.0

using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Microsoft.Extensions.Logging;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.PlaybackEngine;

/// <summary>Converts a <see cref="Score"/> domain object to a <see cref="MidiFile"/>.</summary>
public sealed class ScoreToMidiConverter
{
    private readonly ILogger<ScoreToMidiConverter> _logger;

    // 1 quarter = 1024 ticks in our domain; map to MIDI PPQ
    private const int MidiPPQ = 480;
    private const int DomainPPQ = 1024;

    public ScoreToMidiConverter(ILogger<ScoreToMidiConverter> logger) => _logger = logger;

    public MidiFile Convert(Score score, bool includeMetronome = false, bool includeCountIn = false)
    {
        var file = new MidiFile { TimeDivision = new TicksPerQuarterNoteTimeDivision(MidiPPQ) };

        // Solo semantics: if any staff is soloed, every non-soloed staff is treated as
        // muted for this conversion, on top of its own IsMuted flag.
        bool anySolo = score.Parts.SelectMany(p => p.Staves).Any(s => s.IsSolo);

        // Count-in: the music starts one bar later and that bar gets its own clicks. It is
        // part of the file, so it is as precise as the piece itself. Only the notes move:
        // delaying the tempo event too would play the clicks at MIDI's default 120 BPM.
        var firstMeter = FirstTimeSignature(score);
        int musicStart = includeCountIn ? firstMeter.TicksPerMeasure : 0;

        // Repeats are written out: MIDI has no repeat signs.
        var order = PlaybackOrder.Of(score);
        int index = 0;
        foreach (var staff in score.Parts.SelectMany(p => p.Staves))
        {
            bool effectivelyMuted = staff.IsMuted || (anySolo && !staff.IsSolo);
            file.Chunks.Add(BuildTrack(staff, order, ChannelFor(index), effectivelyMuted, musicStart,
                index == 0 ? score.InitialTempo : null));
            index++;
        }

        // Clicks are baked into the file: far tighter than firing them from a UI timer.
        if (includeMetronome)
            file.Chunks.Add(BuildClickTrack(order.Steps.Select(s => s.Meter), musicStart));
        if (includeCountIn)
            file.Chunks.Add(BuildClickTrack([firstMeter], 0));

        _logger.LogDebug("Converted score '{Title}' to MIDI ({Tracks} tracks)", score.Title, file.Chunks.Count);
        return file;
    }

    /// <summary>Real-time length of the count-in <see cref="Convert"/> would prepend for this
    /// score — the caller (playback engine) needs this to shift a "play from here" seek target
    /// by the same amount, since the whole file gets pushed later by one bar.</summary>
    public static TimeSpan ComputeCountInDuration(Score score)
    {
        var firstTs = score.Parts.SelectMany(p => p.Staves)
            .SelectMany(s => s.Measures).OrderBy(m => m.Number)
            .FirstOrDefault()?.TimeSignature ?? score.InitialTimeSignature;
        double bpm = Math.Max(1, score.InitialTempo);
        int beats = Math.Max(1, firstTs.Numerator);
        double beatSeconds = 60.0 / bpm * (4.0 / Math.Max(1, firstTs.Denominator));
        return TimeSpan.FromSeconds(beats * beatSeconds);
    }

    private const int PercussionChannel = 9;
    private const int MelodicChannels = 15;
    internal const int HighWoodBlock = 76, LowWoodBlock = 77;
    internal const int AccentVelocity = 115, ClickVelocity = 80;

    /// <summary>MIDI channel of the n-th staff. Skips percussion; past 15 staves channels
    /// are shared, which is better than dropping those staves.</summary>
    public static int ChannelFor(int staffIndex)
    {
        int channel = staffIndex % MelodicChannels;
        return channel >= PercussionChannel ? channel + 1 : channel;
    }

    private static SymphoniaLegato.Core.Models.TimeSignature FirstTimeSignature(Score score) =>
        score.Parts.SelectMany(p => p.Staves).SelectMany(s => s.Measures).OrderBy(m => m.Number)
            .FirstOrDefault()?.TimeSignature ?? score.InitialTimeSignature;

    /// <summary>Turns absolute times into a track. MIDI stores each event relative to the
    /// one before, so overlapping notes only work if everything is sorted first; at the
    /// same tick, endings go before beginnings so a repeated note is struck again.</summary>
    private static TrackChunk ToTrack(IEnumerable<MidiEvent> setup, List<(int Tick, bool IsOn, ChannelEvent Event)> notes, int channel)
    {
        var track = new TrackChunk(setup);
        long previous = 0;
        foreach (var (tick, _, e) in notes.OrderBy(n => n.Tick).ThenBy(n => n.IsOn))
        {
            long time = DomainToMidi(tick);
            e.Channel = (FourBitNumber)channel;
            e.DeltaTime = time - previous;
            previous = time;
            track.Events.Add(e);
        }
        return track;
    }

    private static void AddNote(List<(int, bool, ChannelEvent)> events, int start, int end, int midi, int velocity)
    {
        events.Add((start, true, new NoteOnEvent((SevenBitNumber)(byte)midi, (SevenBitNumber)(byte)velocity)));
        events.Add((end, false, new NoteOffEvent((SevenBitNumber)(byte)midi, (SevenBitNumber)0)));
    }

    /// <summary>One wood-block hit per beat, accented on beat 1.</summary>
    private static TrackChunk BuildClickTrack(IEnumerable<SymphoniaLegato.Core.Models.TimeSignature> bars, int start)
    {
        var events = new List<(int, bool, ChannelEvent)>();
        foreach (var meter in bars)
        {
            int beat = DomainPPQ * 4 / Math.Max(1, meter.Denominator);
            for (int b = 0; b < meter.Numerator; b++)
                AddNote(events, start + b * beat, start + b * beat + beat / 4,
                    b == 0 ? HighWoodBlock : LowWoodBlock, b == 0 ? AccentVelocity : ClickVelocity);
            start += meter.TicksPerMeasure;
        }
        return ToTrack([], events, PercussionChannel);
    }

    private static TrackChunk BuildTrack(Staff staff, PlaybackOrder order, int channel, bool effectivelyMuted, int start, int? bpm)
    {
        var ch = (FourBitNumber)channel;
        var setup = new List<MidiEvent>();
        if (bpm is { } tempo) setup.Add(new SetTempoEvent(60_000_000L / Math.Max(1, tempo)));
        setup.Add(new ProgramChangeEvent((SevenBitNumber)(byte)staff.Instrument.MidiProgram) { Channel = ch });
        setup.Add(new ControlChangeEvent((SevenBitNumber)7, (SevenBitNumber)(byte)staff.Volume) { Channel = ch });
        setup.Add(new ControlChangeEvent((SevenBitNumber)10, (SevenBitNumber)(byte)staff.Pan) { Channel = ch });

        var events = new List<(int, bool, ChannelEvent)>();
        // Notes still sounding, by MIDI number. A tied note prolongs its entry instead of
        // starting a new one, so the tie is heard as one long note.
        var sounding = new Dictionary<int, (int Start, int End, int Velocity)>();
        void Release(Func<int, bool> which)
        {
            foreach (int midi in sounding.Keys.Where(which).ToList())
            {
                var (from, to, velocity) = sounding[midi];
                AddNote(events, from, to, midi, velocity);
                sounding.Remove(midi);
            }
        }

        SymphoniaLegato.Core.Models.Note? previous = null;
        var measures = staff.Measures.GroupBy(m => m.Number).ToDictionary(g => g.Key, g => g.First());
        foreach (var step in order.Steps)
        {
            if (step.IsJump) previous = null; // a tie does not reach across a repeat
            foreach (var note in measures.GetValueOrDefault(step.MeasureNumber)?.Notes.OrderBy(n => n.TickOffset) ?? Enumerable.Empty<SymphoniaLegato.Core.Models.Note>())
            {
                bool tied = previous is { IsTiedTo: true, Pitch: { } before } && note.Pitch is { } now
                            && before.MidiNumber == now.MidiNumber;
                previous = note;
                var pitches = note.Pitch is { } root
                    ? note.ChordNotes.Prepend(root).Select(p => p.MidiNumber).Where(m => m is >= 0 and <= 127).ToHashSet() : [];
                Release(midi => !tied || !pitches.Contains(midi));

                int from = start + note.TickOffset, to = from + note.Duration.Ticks;
                foreach (int midi in pitches)
                    sounding[midi] = sounding.TryGetValue(midi, out var held)
                        ? (held.Start, to, held.Velocity)
                        : (from, to, effectivelyMuted ? 0 : Math.Clamp(note.Velocity, 0, 127));
            }
            start += step.Length;
        }
        Release(_ => true);
        return ToTrack(setup, events, channel);
    }

    private static long DomainToMidi(int domainTicks) =>
        (long)domainTicks * MidiPPQ / DomainPPQ;
}
