// File: MusicXmlRoundTripTests.cs
// Description: MusicXML export/import round-trip fidelity tests. Covers what actually survives today (single-staff notes, durations, chords, time/key signature) and explicitly characterizes two real gaps found while writing this file: a grand staff's second staff is silently dropped on export, and notation markup (slurs/dynamics/hairpins/lyrics/articulations/ties) isn't exported at all — see docs/BUGS.md and docs/TODO.md.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-09-15
// Last edit date: 2026-12-28
// Version: 3.0.0

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.ImportExport;
using Xunit;

namespace SymphoniaLegato.Integration.Tests;

public sealed class MusicXmlRoundTripTests
{
    private readonly MusicXmlExporter _exporter = new(NullLogger<MusicXmlExporter>.Instance);
    private readonly MusicXmlImporter _importer = new(NullLogger<MusicXmlImporter>.Instance);

    private async Task<Score> RoundTripAsync(Score score)
    {
        using var stream = new MemoryStream();
        await _exporter.ExportToStreamAsync(score, stream);
        stream.Position = 0;
        return await _importer.ImportFromStreamAsync(stream);
    }

    // Multi-staff and markup coverage lives in FileFormatTests.───────────────────────────────

    [Fact]
    public async Task RoundTrip_PreservesTitleAndComposer()
    {
        var score = Score.CreatePianoScore("Für Elise");
        score.Composer = "Beethoven";

        var result = await RoundTripAsync(score);

        result.Title.Should().Be("Für Elise");
        result.Composer.Should().Be("Beethoven");
    }

    [Fact]
    public async Task RoundTrip_PreservesTimeAndKeySignature()
    {
        var score = Score.CreatePianoScore("Test");
        score.InitialTimeSignature = new TimeSignature(3, 4);
        score.InitialKeySignature  = new KeySignature(2, Mode.Major); // D major
        var staff = score.Parts[0].Staves[0];
        staff.GetOrAddMeasure(1, score.InitialTimeSignature);

        var result = await RoundTripAsync(score);
        var resultMeasure = result.Parts[0].Staves[0].Measures[0];

        resultMeasure.TimeSignature.Numerator.Should().Be(3);
        resultMeasure.TimeSignature.Denominator.Should().Be(4);
        resultMeasure.KeySignatureChange!.Value.Fifths.Should().Be(2);
    }

    [Fact]
    public async Task RoundTrip_PreservesNotePitchDurationAndDots()
    {
        var score = Score.CreatePianoScore("Test");
        var staff = score.Parts[0].Staves[0];
        var measure = staff.GetOrAddMeasure(1, TimeSignature.Common);
        measure.AddNote(new Note
        {
            Duration = new Duration(NoteValue.Eighth, Dots: 1),
            Pitch    = new Pitch(NoteName.F, Accidental.Sharp, 5)
        });

        var result = await RoundTripAsync(score);
        var note = result.Parts[0].Staves[0].Measures[0].Notes.Single();

        note.Pitch.Should().Be(new Pitch(NoteName.F, Accidental.Sharp, 5));
        note.Duration.Value.Should().Be(NoteValue.Eighth);
        note.Duration.Dots.Should().Be(1);
    }

    [Fact]
    public async Task RoundTrip_PreservesRests()
    {
        var score = Score.CreatePianoScore("Test");
        var staff = score.Parts[0].Staves[0];
        var measure = staff.GetOrAddMeasure(1, TimeSignature.Common);
        measure.AddNote(new Note { Duration = Duration.Quarter }); // Pitch null = rest

        var result = await RoundTripAsync(score);

        result.Parts[0].Staves[0].Measures[0].Notes.Single().IsRest.Should().BeTrue();
    }

    [Fact]
    public async Task RoundTrip_PreservesChordNotes()
    {
        var score = Score.CreatePianoScore("Test");
        var staff = score.Parts[0].Staves[0];
        var measure = staff.GetOrAddMeasure(1, TimeSignature.Common);
        var root = new Note { Duration = Duration.Quarter, Pitch = Pitch.MiddleC };
        root.ChordNotes.Add(new Pitch(NoteName.E, Accidental.Natural, 4));
        root.ChordNotes.Add(new Pitch(NoteName.G, Accidental.Natural, 4));
        measure.AddNote(root);

        var result = await RoundTripAsync(score);
        var note = result.Parts[0].Staves[0].Measures[0].Notes.Single();

        note.Pitch.Should().Be(Pitch.MiddleC);
        note.ChordNotes.Should().BeEquivalentTo(
        [
            new Pitch(NoteName.E, Accidental.Natural, 4),
            new Pitch(NoteName.G, Accidental.Natural, 4)
        ]);
    }

    // ── Tuplets ───────────────────────────────────────────────────────

    private static string Show(Measure m) => string.Join(" ", m.Notes.Select(n => $"{(n.IsRest ? "R" : n.Pitch!.Value.Name.ToString())}:{n.Duration}"));

    [Theory]
    [InlineData(2), InlineData(3), InlineData(5), InlineData(6), InlineData(7), InlineData(9)]
    public async Task RoundTrip_PreservesTuplets(int notes)
    {
        var score = Score.CreatePianoScore("Test");
        var measure = score.Parts[0].Staves[0].GetOrAddMeasure(1, TimeSignature.Common);
        for (int tuplet = 0; tuplet < 2; tuplet++) // back to back, to see that they stay two
        {
            var group = Guid.NewGuid();
            for (int i = 0; i < notes; i++)
                measure.AddNote(new Note
                {
                    Duration = new Duration(NoteValue.Sixteenth, 0, TupletRatio.For(notes)), TupletGroup = group,
                    Pitch = i == 1 ? null : new Pitch(NoteName.A, Accidental.Natural, 4)
                });
        }
        measure.AddNote(new Note { Duration = Duration.Eighth, Pitch = new Pitch(NoteName.B, Accidental.Natural, 4) });

        var result = await RoundTripAsync(score);

        result.ImportWarnings.Should().BeEmpty();
        var read = result.Parts[0].Staves[0].Measures[0];
        Show(read).Should().Be(Show(measure));
        read.Notes.Select(n => n.TickOffset).Should().Equal(measure.Notes.Select(n => n.TickOffset));
        read.Notes.GroupBy(n => n.TupletGroup).Select(g => g.Count()).Should().Equal(notes, notes, 1);
    }

    private async Task<Score> ReadNotesAsync(int divisions, string notes)
    {
        string xml = $"""
            <score-partwise version="4.0"><part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
            <part id="P1"><measure number="1"><attributes><divisions>{divisions}</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>
            {notes}</measure></part></score-partwise>
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        return await _importer.ImportFromStreamAsync(stream);
    }

    private static string XmlNote(string step, int duration, string type, string rest = "") =>
        $"<note><pitch><step>{step}</step><octave>4</octave></pitch><duration>{duration}</duration><voice>1</voice><type>{type}</type>{rest}</note>";
    private const string InThree = "<time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>";

    [Fact]
    public async Task ForeignTriplets_WithoutStartAndStopMarks_AreRecognised()
    {
        var score = await ReadNotesAsync(6,
            XmlNote("C", 2, "eighth", InThree) + XmlNote("D", 2, "eighth", InThree) + XmlNote("E", 2, "eighth", InThree)
            + XmlNote("F", 4, "quarter", InThree) + XmlNote("G", 2, "eighth", InThree) + XmlNote("A", 12, "half"));
        var measure = score.Parts[0].Staves[0].Measures[0];
        Show(measure).Should().Be("C:Eighth[3:2] D:Eighth[3:2] E:Eighth[3:2] F:Quarter[3:2] G:Eighth[3:2] A:Half");
        measure.Notes.GroupBy(n => n.TupletGroup).Select(g => g.Count()).Should().Equal(3, 2, 1);
        measure.UsedTicks.Should().Be(4096);
        score.ImportWarnings.Should().BeEmpty();
    }

    [Fact]
    public async Task IncompleteTriplet_IsRounded_WithAWarning()
    {
        var score = await ReadNotesAsync(6, XmlNote("C", 2, "eighth", InThree) + XmlNote("D", 2, "eighth", InThree)
            + "<forward><duration>2</duration></forward>" + XmlNote("E", 6, "quarter"));
        var measure = score.Parts[0].Staves[0].Measures[0];
        measure.Notes.Should().OnlyContain(n => n.TupletGroup == null);
        measure.Notes.Single(n => n.Pitch?.Name == NoteName.E).TickOffset.Should().Be(1024, "what follows keeps its beat");
        score.ImportWarnings.Should().ContainSingle(w => w.Contains("tuplet"));
    }
}
