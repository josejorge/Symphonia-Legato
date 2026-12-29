// File: FileFormatTests.cs
// Description: Proves that nothing a user enters is lost on save/open, and that MusicXML, MIDI and SVG files are read and written correctly.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.2.0

using System.Text;
using FluentAssertions;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Microsoft.Extensions.Logging.Abstractions;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.ImportExport;
using Xunit;
using LayoutEngineImpl = SymphoniaLegato.LayoutEngine.LayoutEngine;
using Note = SymphoniaLegato.Core.Models.Note;

namespace SymphoniaLegato.Integration.Tests;

public sealed class FileFormatTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("symphonia-files").FullName;
    private readonly MusicXmlExporter _exporter = new(NullLogger<MusicXmlExporter>.Instance);
    private readonly MusicXmlImporter _importer = new(NullLogger<MusicXmlImporter>.Instance);
    private readonly MidiImporter _midi = new(NullLogger<MidiImporter>.Instance);

    private EnScoreRepository Repository => new(_importer, _exporter, NullLogger<EnScoreRepository>.Instance, _midi);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static Pitch P(NoteName name, int octave, Accidental accidental = Accidental.Natural) => new(name, accidental, octave);
    private static Note N(NoteName name, int octave, Duration? duration = null) =>
        new() { Pitch = P(name, octave), Duration = duration ?? Duration.Quarter };

    private async Task<Score> SaveAndLoadAsync(Score score)
    {
        string path = Path.Combine(_dir, "score.enscore");
        await Repository.SaveAsync(score, path);
        return (await Repository.LoadAsync(path))!;
    }

    private Task<Score> ReadXmlAsync(string body) => _importer.ImportFromStreamAsync(new MemoryStream(Encoding.UTF8.GetBytes(
        "<score-partwise><part-list><score-part id='P1'><part-name>Piano</part-name></score-part></part-list>" +
        $"<part id='P1'>{body}</part></score-partwise>")));

    // ── Save and open ─────────────────────────────────────────────────

    [Fact]
    public async Task BothHands_SurviveSaving()
    {
        var score = Score.CreatePianoScore("Two hands");
        score.Parts[0].Staves[0].GetOrAddMeasure(1, TimeSignature.Common).AddNote(N(NoteName.C, 5));
        score.Parts[0].Staves[1].GetOrAddMeasure(1, TimeSignature.Common).AddNote(N(NoteName.C, 3));
        score.Parts[0].Staves[1].GetOrAddMeasure(2, TimeSignature.Common).AddNote(N(NoteName.G, 2, Duration.Half));

        var staves = (await SaveAndLoadAsync(score)).Parts.Should().ContainSingle().Subject.Staves;

        staves.Should().HaveCount(2);
        staves[0].DefaultClef.Should().Be(Clef.Treble);
        staves[1].DefaultClef.Should().Be(Clef.Bass);
        staves[0].Measures[0].Notes.Single().Pitch.Should().Be(P(NoteName.C, 5));
        staves[1].Measures.SelectMany(m => m.Notes).Select(n => n.Pitch).Should().Equal(P(NoteName.C, 3), P(NoteName.G, 2));
        staves[1].Measures[1].Notes[0].Duration.Should().Be(Duration.Half);
    }

    [Fact]
    public async Task EveryMarking_SurvivesSaving()
    {
        var score = Score.CreatePianoScore("Markings");
        var staff = score.Parts[0].Staves[0];
        var m1 = staff.GetOrAddMeasure(1, TimeSignature.Common);
        var m2 = staff.GetOrAddMeasure(2, TimeSignature.Common);
        var first = N(NoteName.C, 5);
        first.Articulation = Articulation.Staccato;
        first.Fingering = 3;
        first.Velocity = 101;
        first.Hand = Hand.Right;
        first.Lyrics.Add(new Lyric { NoteId = first.Id, Text = "la", Syllable = LyricSyllable.Begin });
        var tied = N(NoteName.D, 5, new Duration(NoteValue.Half, 1));
        tied.IsTiedTo = true;
        m1.AddNote(first);
        m1.AddNote(tied);
        var last = N(NoteName.D, 5);
        m2.AddNote(last);
        m1.Slurs.Add(new Slur { StartNoteId = first.Id, EndNoteId = last.Id, StartMeasure = 1, EndMeasure = 2 });
        m1.Dynamics.Add(new Dynamic { Level = DynamicLevel.Ff, TickOffset = 1024 });
        m1.Hairpins.Add(new Hairpin { Type = HairpinType.Decrescendo, StartTick = 1024, EndTick = 3072 });
        m1.TempoMarkings.Add(new TempoMarking { Text = "Allegro", BPM = 132, TickOffset = 0 });
        m2.EndBarline = BarlineType.RepeatEnd;

        var loaded = (await SaveAndLoadAsync(score)).Parts[0].Staves[0];
        var (a, b) = (loaded.Measures[0], loaded.Measures[1]);

        a.Notes[0].Should().BeEquivalentTo(new { Articulation = Articulation.Staccato, Fingering = 3, Velocity = 101, Hand = Hand.Right });
        a.Notes[0].Lyrics.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Text = "la", Syllable = LyricSyllable.Begin });
        a.Notes[1].IsTiedTo.Should().BeTrue();
        a.Slurs.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { StartNoteId = a.Notes[0].Id, EndNoteId = b.Notes[0].Id, StartMeasure = 1, EndMeasure = 2 });
        a.Dynamics.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Level = DynamicLevel.Ff, TickOffset = 1024 });
        a.Hairpins.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Type = HairpinType.Decrescendo, StartTick = 1024, EndTick = 3072 });
        a.TempoMarkings.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Text = "Allegro", BPM = 132 });
        b.EndBarline.Should().Be(BarlineType.RepeatEnd);
    }

    [Fact]
    public async Task DetailsMixerAndAnnotations_SurviveSaving()
    {
        var score = Score.CreatePianoScore("Title");
        score.Subtitle = "Sub"; score.Composer = "C"; score.Lyricist = "L"; score.Arranger = "A"; score.Notes = "practise";
        score.InitialTempo = 77;
        score.SetPageSize(PageSize.Letter);
        var bass = score.Parts[0].Staves[1];
        bass.Volume = 40; bass.Pan = 20; bass.IsMuted = true;
        score.GetOrCreateAnnotation(1).AddStroke(new AnnotationStroke { Color = "#44AAFF", Points = [(1, 2), (3, 4)] });

        var loaded = await SaveAndLoadAsync(score);

        loaded.Should().BeEquivalentTo(new
        {
            Title = "Title", Subtitle = "Sub", Composer = "C", Lyricist = "L", Arranger = "A", Notes = "practise",
            InitialTempo = 77, PageSize = PageSize.Letter, score.PageWidthMm, score.PageHeightMm
        });
        loaded.Parts[0].Staves[1].Should().BeEquivalentTo(new { Volume = 40, Pan = 20, IsMuted = true });
        loaded.Annotations.Single().Strokes.Single().Points.Should().Equal((1, 2), (3, 4));
        // The hidden playback tempo must not come back as a printed marking.
        loaded.Parts[0].Staves.SelectMany(s => s.Measures).SelectMany(m => m.TempoMarkings).Should().BeEmpty();
    }

    [Fact]
    public async Task KeyMeterAndClefChanges_SurviveSaving()
    {
        var score = Score.CreatePianoScore("Changes");
        score.InitialKeySignature = new KeySignature(-3, Mode.Minor);
        foreach (var staff in score.Parts[0].Staves)
        {
            staff.GetOrAddMeasure(1, TimeSignature.Common);
            staff.GetOrAddMeasure(2, new TimeSignature(6, 8)).KeySignatureChange = new KeySignature(2, Mode.Major);
        }
        score.Parts[0].Staves[1].Measures[1].ClefChange = Clef.Treble;

        var loaded = await SaveAndLoadAsync(score);

        loaded.InitialKeySignature.Should().Be(new KeySignature(-3, Mode.Minor));
        var second = loaded.Parts[0].Staves[1].Measures[1];
        second.TimeSignature.Should().Be(new TimeSignature(6, 8));
        second.KeySignatureChange.Should().Be(new KeySignature(2, Mode.Major));
        second.ClefChange.Should().Be(Clef.Treble);
        loaded.Parts[0].Staves[0].Measures[1].ClefChange.Should().BeNull();
    }

    [Fact]
    public async Task LineBreaks_SurviveSaving_ButOtherProgramsPageLayoutIsIgnored()
    {
        var score = Score.CreatePianoScore("Lines");
        foreach (var staff in score.Parts[0].Staves)
            for (int m = 1; m <= 4; m++) staff.GetOrAddMeasure(m, TimeSignature.Common).StartsNewLine = m == 3;

        foreach (var staff in (await SaveAndLoadAsync(score)).Parts[0].Staves)
            staff.Measures.Select(m => m.StartsNewLine).Should().Equal(false, false, true, false);

        var foreign = await ReadXmlAsync("<measure number='1'/><measure number='2'><print new-system='yes'/></measure>");
        foreign.Parts[0].Staves[0].Measures.Should().OnlyContain(m => !m.StartsNewLine);
    }

    [Fact]
    public async Task Saving_WorksAfterAnInterruptedSaveLeftItsTemporaryFile()
    {
        string path = Path.Combine(_dir, "score.enscore");
        await Repository.SaveAsync(Score.CreatePianoScore("One"), path);
        foreach (string suffix in new[] { ".tmp", "~" }) await File.WriteAllTextAsync(path + suffix, "left over");

        await Repository.SaveAsync(Score.CreatePianoScore("Two"), path);

        (await Repository.LoadAsync(path))!.Title.Should().Be("Two");
    }

    [Fact]
    public async Task Open_AcceptsMusicXmlFiles()
    {
        var score = Score.CreatePianoScore("Plain");
        score.Parts[0].Staves[0].GetOrAddMeasure(1, TimeSignature.Common).AddNote(N(NoteName.A, 4));
        string path = Path.Combine(_dir, "plain.musicxml");
        await using (var file = File.Create(path)) await _exporter.ExportToStreamAsync(score, file);

        (await Repository.LoadAsync(path))!.Parts[0].Staves[0].Measures[0].Notes[0].Pitch.Should().Be(P(NoteName.A, 4));
    }

    // ── MusicXML from other programs ──────────────────────────────────

    [Fact]
    public async Task Import_FillsGapsWithRests()
    {
        var score = await ReadXmlAsync("<measure number='1'><attributes><divisions>1</divisions></attributes>" +
            "<forward><duration>2</duration></forward>" +
            "<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note></measure>");

        var notes = score.Parts[0].Staves[0].Measures[0].Notes;
        notes.Select(n => (n.IsRest, n.TickOffset)).Should().Equal((true, 0), (false, 2048));
    }

    [Fact]
    public async Task Import_ReportsWhatItHadToLeaveOut()
    {
        const string pitch = "<pitch><step>C</step><octave>4</octave></pitch>";
        var score = await ReadXmlAsync("<measure number='1'><attributes><divisions>1</divisions></attributes>" +
            $"<note><grace/>{pitch}</note><note>{pitch}<duration>4</duration><type>whole</type></note></measure>");

        score.Parts[0].Staves[0].Measures[0].Notes.Should().ContainSingle();
        score.ImportWarnings.Should().ContainSingle().Which.Should().Contain("grace");
    }

    [Fact]
    public async Task Import_DoesNotCrashOnMalformedNumbers()
    {
        var score = await ReadXmlAsync("<measure number='x'><attributes><divisions>?</divisions><key><fifths/></key></attributes>" +
            "<note><rest/><duration>abc</duration></note></measure>");
        score.Parts[0].Staves[0].Measures.Should().ContainSingle();
    }

    [Fact]
    public async Task Open_AcceptsCompressedMusicXml()
    {
        var score = Score.CreatePianoScore("Zipped");
        score.Parts[0].Staves[0].GetOrAddMeasure(1, TimeSignature.Common).AddNote(N(NoteName.A, 4));
        string path = Path.Combine(_dir, "zipped.mxl");
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        {
            await using (var container = zip.CreateEntry("META-INF/container.xml").Open())
                container.Write("<container><rootfiles><rootfile full-path='music/a.xml'/></rootfiles></container>"u8);
            await using var music = zip.CreateEntry("music/a.xml").Open();
            await _exporter.ExportToStreamAsync(score, music);
        }

        (await Repository.LoadAsync(path))!.Title.Should().Be("Zipped");
    }

    [Fact]
    public async Task FilesFromVersion3_StillOpen_WithoutAStrayTempoMark()
    {
        // Version 3 wrote one staff and printed a tempo direction on every score.
        const string xml = "<score-partwise><work><work-title>Old</work-title></work>" +
            "<identification><encoding><software>Symphonia Legato 1.0</software></encoding></identification>" +
            "<part-list><score-part id='P1'><part-name>Piano</part-name></score-part></part-list><part id='P1'><measure number='1'>" +
            "<attributes><divisions>1024</divisions></attributes>" +
            "<direction><direction-type><metronome><beat-unit>quarter</beat-unit><per-minute>90</per-minute></metronome></direction-type></direction>" +
            "<note><pitch><step>G</step><octave>4</octave></pitch><duration>1024</duration><type>quarter</type></note>" +
            "</measure></part></score-partwise>";

        var score = await _importer.ImportFromStreamAsync(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

        score.Title.Should().Be("Old");
        score.InitialTempo.Should().Be(90);
        var measure = score.Parts[0].Staves[0].Measures[0];
        measure.Notes.Should().ContainSingle().Which.Pitch.Should().Be(P(NoteName.G, 4));
        measure.TempoMarkings.Should().BeEmpty();
    }

    // ── MIDI ──────────────────────────────────────────────────────────

    private async Task<Score> ReadMidiAsync(params (long Start, long Length, int Pitch)[] notes)
    {
        var events = notes.SelectMany(n => new (long Time, MidiEvent Event)[]
        {
            (n.Start, new NoteOnEvent((SevenBitNumber)(byte)n.Pitch, (SevenBitNumber)80)),
            (n.Start + n.Length, new NoteOffEvent((SevenBitNumber)(byte)n.Pitch, (SevenBitNumber)0))
        }).OrderBy(e => e.Time).ThenBy(e => e.Event is NoteOnEvent).ToList();
        var track = new TrackChunk(new SetTempoEvent(600_000)); // 100 BPM
        long previous = 0;
        foreach (var (time, e) in events) { e.DeltaTime = time - previous; previous = time; track.Events.Add(e); }
        var file = new MidiFile(track) { TimeDivision = new TicksPerQuarterNoteTimeDivision(480) };
        string path = Path.Combine(_dir, "in.mid");
        file.Write(path, overwriteFile: true);
        return await _midi.ImportAsync(path);
    }

    [Fact]
    public async Task Midi_LongPiece_DoesNotDrift()
    {
        // 64 quarter notes: with the old integer division the last one landed 4 beats early.
        var score = await ReadMidiAsync(Enumerable.Range(0, 64).Select(i => (i * 480L, 480L, 60 + i % 12)).ToArray());

        var measures = score.Parts[0].Staves[0].Measures;
        measures.Should().HaveCount(16);
        measures.Should().OnlyContain(m => m.Notes.Count == 4 && m.Notes.All(n => n.Duration == Duration.Quarter));
        score.InitialTempo.Should().Be(100);
    }

    [Fact]
    public async Task Midi_ChordsMerge_AndSilenceBecomesRests()
    {
        var score = await ReadMidiAsync((480, 480, 60), (480, 480, 64), (480, 480, 67));

        var notes = score.Parts[0].Staves[0].Measures[0].Notes;
        notes.Should().HaveCount(2);
        notes[0].IsRest.Should().BeTrue();
        notes[1].Pitch!.Value.MidiNumber.Should().Be(60);
        notes[1].ChordNotes.Select(p => p.MidiNumber).Should().Equal(64, 67);
    }

    [Fact]
    public async Task Midi_NoteAcrossABarLine_IsTied()
    {
        var measures = (await ReadMidiAsync((3 * 480, 2 * 480, 60))).Parts[0].Staves[0].Measures;

        measures[0].Notes[^1].Should().BeEquivalentTo(new { Duration = Duration.Quarter, IsTiedTo = true });
        measures[1].Notes[0].Should().BeEquivalentTo(new { Duration = Duration.Quarter, IsTiedTo = false });
    }

    // ── SVG ───────────────────────────────────────────────────────────

    [Fact]
    public void Svg_ExportsEveryPage_AsWellFormedXml()
    {
        var score = Score.CreatePianoScore("Long");
        foreach (var staff in score.Parts[0].Staves)
            for (int m = 1; m <= 120; m++)
                for (int i = 0; i < 4; i++) staff.GetOrAddMeasure(m, TimeSignature.Common).AddNote(N(NoteName.C, 4));

        var pages = new ScoreSvgExporter(new LayoutEngineImpl(NullLogger<LayoutEngineImpl>.Instance),
            SymphoniaLegato.Rendering.LelandGlyphs.Instance).ExportAllPages(score);

        pages.Count.Should().BeGreaterThan(1);
        int heads = pages.Sum(p => System.Xml.Linq.XDocument.Parse(p).Descendants().Count(e => (string?)e.Attribute("class") == "notehead"));
        heads.Should().Be(2 * 120 * 4, "every notehead appears on exactly one page");
    }

    // ── Repeats and the music font ────────────────────────────────────

    [Fact]
    public async Task RepeatsAndEndings_SurviveSavingAndLoading()
    {
        var score = Score.CreatePianoScore("Repeats");
        foreach (var staff in score.Parts[0].Staves)
            for (int m = 1; m <= 6; m++) staff.GetOrAddMeasure(m, TimeSignature.Common);
        foreach (var staff in score.Parts[0].Staves)
        {
            staff.GetMeasure(2)!.StartBarline = BarlineType.RepeatStart;
            staff.GetMeasure(3)!.Endings = staff.GetMeasure(4)!.Endings = [1, 2]; // one bracket, two measures
            staff.GetMeasure(4)!.EndBarline = BarlineType.RepeatEnd;
            staff.GetMeasure(5)!.Endings = [3]; // open at the end, plain bar line
            staff.GetMeasure(6)!.EndBarline = BarlineType.Final;
        }

        foreach (var staff in (await SaveAndLoadAsync(score)).Parts[0].Staves)
        {
            var measures = staff.Measures.OrderBy(m => m.Number).ToList();
            measures.Select(m => string.Join("+", m.Endings)).Should().Equal("", "", "1+2", "1+2", "3", "");
            measures[1].StartBarline.Should().Be(BarlineType.RepeatStart);
            measures.Select(m => m.EndBarline).Should().Equal(BarlineType.Single, BarlineType.Single, BarlineType.Single,
                BarlineType.RepeatEnd, BarlineType.Single, BarlineType.Final);
        }
    }

    [Fact]
    public void MusicFont_HasEverySymbolWeUse()
    {
        var font = SymphoniaLegato.Rendering.LelandGlyphs.Instance;
        var used = Enum.GetValues<SymphoniaLegato.Core.Interfaces.MusicSymbol>()
            .Concat(Enumerable.Range(1, 9).Select(d => SymphoniaLegato.Core.Interfaces.MusicSymbol.TimeDigit0 + d));
        used.Where(s => !font.Contains(s) || font.Outline(s).Length == 0).Should().BeEmpty();
        // Known measurements of the font, so a wrong scale or a flipped outline shows up.
        font.Advance(SymphoniaLegato.Core.Interfaces.MusicSymbol.NoteheadBlack).Should().BeApproximately(1.3, 0.05);
        font.Bounds(SymphoniaLegato.Core.Interfaces.MusicSymbol.GClef).Top.Should().BeApproximately(-4.45, 0.05);
    }
}
