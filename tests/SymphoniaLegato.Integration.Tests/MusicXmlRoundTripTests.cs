// File: MusicXmlRoundTripTests.cs
// Description: MusicXML export/import round-trip fidelity tests. Covers what actually survives today (single-staff notes, durations, chords, time/key signature) and explicitly characterizes two real gaps found while writing this file: a grand staff's second staff is silently dropped on export, and notation markup (slurs/dynamics/hairpins/lyrics/articulations/ties) isn't exported at all — see docs/BUGS.md and docs/TODO.md.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-09-15
// Last edit date: 2026-12-28
// Version: 2.0.0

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
}
