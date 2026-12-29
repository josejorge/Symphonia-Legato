// File: MidiImporter.cs
// Description: Imports a MIDI file into the domain model, mapping each track to a Part/Staff.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 2.0.1

using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Microsoft.Extensions.Logging;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;
using DomainTimeSignature = SymphoniaLegato.Core.Models.TimeSignature;
using MidiNote = Melanchall.DryWetMidi.Interaction.Note;
using DomainNote = SymphoniaLegato.Core.Models.Note;

namespace SymphoniaLegato.ImportExport;

/// <summary>
/// Imports a Standard MIDI File (.mid) into a <see cref="Score"/>.
/// Each instrument (track and channel) becomes a <see cref="Part"/> with one <see cref="Staff"/>.
/// </summary>
public sealed class MidiImporter : IScoreImporter
{
    private readonly ILogger<MidiImporter> _logger;

    public ImportFormat Format => ImportFormat.Midi;
    public IReadOnlyList<string> FileExtensions => [".mid", ".midi"];

    public MidiImporter(ILogger<MidiImporter> logger) => _logger = logger;

    public async Task<Score> ImportAsync(string filePath, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(filePath);
        return await ImportFromStreamAsync(stream, ct);
    }

    public Task<Score> ImportFromStreamAsync(Stream stream, CancellationToken ct = default)
    {
        var midiFile = MidiFile.Read(stream);
        var score = ConvertToScore(midiFile);
        _logger.LogInformation("Imported MIDI: {Parts} tracks", score.Parts.Count);
        return Task.FromResult(score);
    }

    /// <summary>Note starts and ends are rounded to this grid (a 32nd note).</summary>
    private const int Grid = (int)NoteValue.ThirtySecond;
    private const int DrumChannel = 9;
    private const int DefaultPpq = 480;

    private static Score ConvertToScore(MidiFile midiFile)
    {
        var score = new Score { Title = "Imported from MIDI" };
        double ppq = midiFile.TimeDivision is TicksPerQuarterNoteTimeDivision tpq ? tpq.TicksPerQuarterNote : DefaultPpq;
        // Divide only at the end: 1024/480 is 2.13, and rounding that to 2 first (as this
        // did before) made every note drift earlier the further it was into the piece.
        int ToTicks(long midi) => (int)Math.Round(midi * Duration.Quarter.Ticks / ppq / Grid) * Grid;

        var tempoMap = midiFile.GetTempoMap();
        score.InitialTempo = Math.Max(1, (int)Math.Round(tempoMap.GetTempoAtTime(new MidiTimeSpan(0)).BeatsPerMinute));

        var meters = tempoMap.GetTimeSignatureChanges()
            .Select(c => (Tick: ToTicks(c.Time), Value: new DomainTimeSignature(c.Value.Numerator, c.Value.Denominator))).ToList();
        score.InitialTimeSignature = meters.Where(m => m.Tick == 0).Select(m => (DomainTimeSignature?)m.Value).LastOrDefault()
                                     ?? DomainTimeSignature.Common;

        // One staff per track and channel: a "format 0" file keeps every instrument in one track.
        var groups = midiFile.GetTrackChunks()
            .SelectMany(t => t.GetNotes().GroupBy(n => (int)n.Channel).Select(g => (Track: t, Channel: g.Key, Notes: g.ToList())))
            .ToList();
        if (groups.RemoveAll(g => g.Channel == DrumChannel) > 0)
            score.ImportWarnings.Add("Drum tracks were left out");

        int endTick = groups.Count == 0 ? 0 : groups.Max(g => g.Notes.Max(n => ToTicks(n.Time + n.Length)));
        var bars = BuildBars(score.InitialTimeSignature, meters, endTick);
        bool shortened = false;

        foreach (var (track, channel, notes) in groups)
        {
            string name = track.Events.OfType<SequenceTrackNameEvent>().FirstOrDefault()?.Text is { Length: > 0 } text
                ? text : $"Track {score.Parts.Count + 1}";
            var program = track.Events.OfType<ProgramChangeEvent>().FirstOrDefault(e => e.Channel == channel)?.ProgramNumber;
            var part = new Part { Name = name, ShortName = name[..Math.Min(4, name.Length)], OrderIndex = score.Parts.Count };
            var staff = new Staff
            {
                Name = name,
                Instrument = new Instrument { Name = name, ShortName = part.ShortName, MidiProgram = program is { } p ? (byte)p : 0 },
                DefaultClef = notes.Average(n => (double)n.NoteNumber) >= 60 ? Clef.Treble : Clef.Bass
            };
            for (int i = 0; i < bars.Count; i++)
                staff.Measures.Add(new Measure { Number = i + 1, TimeSignature = bars[i].Meter });

            shortened |= FillStaff(staff, bars, notes
                .Select(n => (Start: ToTicks(n.Time), End: Math.Max(ToTicks(n.Time) + Grid, ToTicks(n.Time + n.Length)), Note: n))
                .GroupBy(n => n.Start).OrderBy(g => g.Key)
                .Select(g => (g.Key, g.Max(n => n.End), g.OrderBy(n => (int)n.Note.NoteNumber).Select(n => n.Note).ToList())).ToList());

            part.Staves.Add(staff);
            score.Parts.Add(part);
        }

        if (shortened) score.ImportWarnings.Add("Overlapping notes were shortened: MIDI import uses one voice per staff");
        if (score.Parts.Count == 0) throw new InvalidDataException("The MIDI file contains no notes");
        return score;
    }

    /// <summary>Lays out bar lines over the whole piece, following meter changes.</summary>
    private static List<(int Start, DomainTimeSignature Meter)> BuildBars(DomainTimeSignature initial,
        List<(int Tick, DomainTimeSignature Value)> changes, int endTick)
    {
        var bars = new List<(int, DomainTimeSignature)>();
        int start = 0;
        do
        {
            var meter = changes.Where(c => c.Tick <= start).Select(c => (DomainTimeSignature?)c.Value).LastOrDefault() ?? initial;
            bars.Add((start, meter));
            start += meter.TicksPerMeasure;
        } while (start < endTick);
        return bars;
    }

    /// <summary>Writes chords into the bars: ends each at the next one's start, and ties
    /// whatever crosses a bar line. Returns true if a note lost audible length.</summary>
    private static bool FillStaff(Staff staff, List<(int Start, DomainTimeSignature Meter)> bars,
        List<(int Start, int End, List<MidiNote> Notes)> chords)
    {
        bool shortened = false;
        int bar = 0;
        for (int c = 0; c < chords.Count; c++)
        {
            var (start, end, notes) = chords[c];
            if (c + 1 < chords.Count && end > chords[c + 1].Start)
            {
                shortened |= end - chords[c + 1].Start > Grid; // a slight overlap is just legato
                end = chords[c + 1].Start;
            }

            while (start < end)
            {
                while (start >= bars[bar].Start + bars[bar].Meter.TicksPerMeasure) bar++;
                int barStart = bars[bar].Start;
                int stop = Math.Min(end, barStart + bars[bar].Meter.TicksPerMeasure);
                var note = new DomainNote
                {
                    Pitch = Pitch.FromMidi(notes[0].NoteNumber), Velocity = notes.Max(n => (int)n.Velocity), IsTiedTo = stop < end
                };
                note.ChordNotes.AddRange(notes.Skip(1).Select(n => Pitch.FromMidi(n.NoteNumber)).Where(p => p != note.Pitch).Distinct());
                NoteSequencer.Place(staff.Measures[bar], note, start - barStart, stop - barStart);
                start = stop;
            }
        }
        return shortened;
    }
}
