// File: VoiceFileAndLayoutTests.cs
// Description: Two voices on one staff in files (our own and other programs' MusicXML) and on the page: colliding noteheads, rests, stems.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.ImportExport;
using SymphoniaLegato.NotationEngine;
using Xunit;
using LayoutEngineImpl = SymphoniaLegato.LayoutEngine.LayoutEngine;

namespace SymphoniaLegato.Integration.Tests;

public sealed class VoiceFileAndLayoutTests
{
    private readonly MusicXmlExporter _exporter = new(NullLogger<MusicXmlExporter>.Instance);
    private readonly MusicXmlImporter _importer = new(NullLogger<MusicXmlImporter>.Instance);

    private static Note N(NoteName name, NoteValue value, int voice = 1, int octave = 4) =>
        new() { Voice = voice, Pitch = new Pitch(name, Accidental.Natural, octave), Duration = new Duration(value) };
    private static Note Rest(NoteValue value, int voice) => new() { Voice = voice, Duration = new Duration(value) };

    private static string Show(Measure measure, int voice) => string.Join(" ", measure.In(voice).Select(n =>
        $"{(n.IsRest ? "R" : n.Pitch!.Value.Name.ToString())}{string.Concat(n.ChordNotes.Select(p => p.Name))}{(int)n.Duration.Value}@{n.TickOffset}"));

    // ── Files ─────────────────────────────────────────────────────────

    [Fact]
    public async Task RoundTrip_KeepsBothVoices_TheirTiesAndSlurs()
    {
        var score = Score.CreatePianoScore("Voices");
        var editor = new ScoreEditor(score, NullLogger<ScoreEditor>.Instance);
        editor.AddMeasures(score.TotalMeasures, 3 - score.TotalMeasures);
        foreach (var staff in score.Parts[0].Staves)
        {
            var melody = new[] { NoteName.G, NoteName.A, NoteName.B, NoteName.G }.Select(n => N(n, NoteValue.Quarter)).ToList();
            foreach (var note in melody) editor.AddNote(staff.Id, 1, note);
            var held = N(NoteName.C, NoteValue.Whole, 2);
            editor.AddNote(staff.Id, 1, held);
            editor.AddNote(staff.Id, 2, N(NoteName.C, NoteValue.Half, 2)); // voice 1 is empty here
            editor.SetTie(staff.Id, 1, held.Id, true);
            editor.AddSlur(staff.Id, 1, new Slur { StartNoteId = melody[0].Id, EndNoteId = melody[3].Id, StartMeasure = 1, EndMeasure = 1 });
        }
        editor.AddNote(score.Parts[0].Staves[0].Id, 3, Rest(NoteValue.Whole, 2)); // only a rest

        using var stream = new MemoryStream();
        await _exporter.ExportToStreamAsync(score, stream);
        stream.Position = 0;
        var read = await _importer.ImportFromStreamAsync(stream);

        read.ImportWarnings.Should().BeEmpty();
        foreach (var staff in read.Parts[0].Staves)
        {
            Show(staff.GetMeasure(1)!, 1).Should().Be("G1024@0 A1024@1024 B1024@2048 G1024@3072");
            Show(staff.GetMeasure(1)!, 2).Should().Be("C4096@0");
            Show(staff.GetMeasure(2)!, 2).Should().StartWith("C2048@0");
            staff.GetMeasure(1)!.In(2)[0].IsTiedTo.Should().BeTrue();
            staff.GetMeasure(1)!.Slurs.Should().ContainSingle();
            staff.GetMeasure(1)!.Slurs[0].EndNoteId.Should().Be(staff.GetMeasure(1)!.In(1)[3].Id);
        }
        read.Parts[0].Staves[0].GetMeasure(3)!.HasTwoVoices.Should().BeTrue("a rest written in voice 2 stays there");
    }

    private async Task<Score> ReadAsync(params string[] measures)
    {
        string xml = $"""
            <score-partwise version="4.0"><part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list><part id="P1">
            {string.Concat(measures.Select((m, i) => $"<measure number=\"{i + 1}\">{(i > 0 ? "" : "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>")}{m}</measure>"))}
            </part></score-partwise>
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        return await _importer.ImportFromStreamAsync(stream);
    }

    private static string Xml(string step, int beats, int voice)
    {
        string type = beats switch { 1 => "quarter", 2 => "half", _ => "whole" };
        string what = step == "R" ? "<rest/>" : $"<pitch><step>{step}</step><octave>4</octave></pitch>";
        return $"<note>{what}<duration>{beats}</duration><voice>{voice}</voice><type>{type}</type></note>";
    }
    private const string Back = "<backup><duration>4</duration></backup>";

    [Fact]
    public async Task OtherProgramsVoices_AreKept_WhateverTheirNumbers()
    {
        var score = await ReadAsync(
            Xml("G", 1, 1) + Xml("A", 1, 1) + Xml("B", 2, 1) + Back + Xml("C", 2, 3) + Xml("D", 2, 3),
            Xml("G", 4, 1) + Back + Xml("R", 4, 3)); // the second voice only rests here
        var staff = score.Parts[0].Staves[0];
        Show(staff.GetMeasure(1)!, 1).Should().Be("G1024@0 A1024@1024 B2048@2048");
        Show(staff.GetMeasure(1)!, 2).Should().Be("C2048@0 D2048@2048");
        staff.GetMeasure(2)!.HasTwoVoices.Should().BeFalse("a voice that only rests isn't shown");
        score.ImportWarnings.Should().BeEmpty();
    }

    [Fact]
    public async Task AThirdVoice_JoinsChordsWhereItCan_AndTheRestIsReported()
    {
        var score = await ReadAsync(Xml("G", 1, 1) + Xml("A", 1, 1) + Xml("B", 1, 1) + Xml("G", 1, 1) + Back
            + Xml("C", 2, 2) + Xml("D", 2, 2) + Back + Xml("E", 4, 3));
        Show(score.Parts[0].Staves[0].GetMeasure(1)!, 1).Should().Be("GE1024@0 A1024@1024 B1024@2048 G1024@3072");
        score.ImportWarnings.Should().BeEmpty();

        score = await ReadAsync(Xml("G", 4, 1) + Back + Xml("C", 4, 2) + Back + Xml("R", 1, 3) + Xml("E", 1, 3));
        score.ImportWarnings.Should().ContainSingle(w => w.Contains("third or fourth voice"));
    }

    // ── Page ──────────────────────────────────────────────────────────

    private static List<RenderedNoteElement> LayOut(params Note[] notes)
    {
        var score = Score.CreatePianoScore("Test");
        var editor = new ScoreEditor(score, NullLogger<ScoreEditor>.Instance);
        editor.AddMeasures(score.TotalMeasures, 1);
        foreach (var note in notes) editor.AddNote(score.Parts[0].Staves[0].Id, 1, note);
        var layout = new LayoutEngineImpl(NullLogger<LayoutEngineImpl>.Instance).ComputeLayout(score, new LayoutOptions());
        return layout.Pages[0].Systems[0].Staves[0].Measures[0].Elements.ToList();
    }

    [Theory]
    [InlineData(NoteName.G, NoteValue.Quarter, NoteName.C, NoteValue.Quarter, false)] // far apart
    [InlineData(NoteName.G, NoteValue.Quarter, NoteName.F, NoteValue.Quarter, true)]  // a step apart
    [InlineData(NoteName.G, NoteValue.Quarter, NoteName.G, NoteValue.Eighth, false)]  // one shared notehead
    [InlineData(NoteName.G, NoteValue.Quarter, NoteName.G, NoteValue.Half, true)]     // black and white cannot share
    [InlineData(NoteName.E, NoteValue.Quarter, NoteName.G, NoteValue.Quarter, true)]  // voices crossing
    public void CollidingNoteheads_StandSideBySide(NoteName upper, NoteValue upperValue, NoteName lower, NoteValue lowerValue, bool apart)
    {
        var elements = LayOut(N(upper, upperValue), N(lower, lowerValue, 2));
        double shift = elements.Single(e => e.Voice == 2).X - elements.Single(e => e.Voice == 1).X;
        if (apart) shift.Should().BeGreaterThan(5); else shift.Should().Be(0);
    }

    [Fact]
    public void Rests_MoveOutOfTheWay_AndStemsPointApart()
    {
        var elements = LayOut(Rest(NoteValue.Quarter, 1), N(NoteName.C, NoteValue.Quarter, octave: 5),
            N(NoteName.E, NoteValue.Quarter, 2), Rest(NoteValue.Quarter, 2));
        elements.Single(e => e is { Voice: 1, IsRest: true }).StaffPosition.Should().BeGreaterThan(5);
        elements.Single(e => e is { Voice: 2, IsRest: true }).StaffPosition.Should().BeLessThan(5);
        elements.Single(e => e is { Voice: 1, IsRest: false }).Stem.Should().Be(StemDirection.Up);
        elements.Single(e => e is { Voice: 2, IsRest: false }).Stem.Should().Be(StemDirection.Down);

        // A half rest would touch the G on the second line, so it goes below the staff.
        LayOut(N(NoteName.G, NoteValue.Quarter), Rest(NoteValue.Half, 2)).Single(e => e.IsRest).StaffPosition.Should().BeLessThan(1);
        LayOut(Rest(NoteValue.Quarter, 1)).Single().StaffPosition.Should().Be(5, "a single voice rests in the middle");
    }
}
