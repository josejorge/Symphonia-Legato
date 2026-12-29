// File: MusicXmlImporter.cs
// Description: Imports MusicXML 4.0 files into the domain model.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 4.0.0

using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.ImportExport;

/// <summary>
/// Imports MusicXML (plain or compressed .mxl) into the domain model.
/// <para>The model holds two voices per staff and no grace notes. What cannot be
/// represented is simplified, never silently: see <see cref="Score.ImportWarnings"/>.</para>
/// </summary>
public sealed class MusicXmlImporter : IScoreImporter
{
    /// <summary>Notes of an incomplete or nested tuplet are rounded to this grid (a 32nd) so bars keep their length.</summary>
    private const int TupletGrid = (int)NoteValue.ThirtySecond;
    /// <summary>What releases before 4.0 wrote; their files printed a tempo mark on every score.</summary>
    private const string LegacySoftwareName = "Symphonia Legato 1.0";

    private readonly ILogger<MusicXmlImporter> _logger;

    public ImportFormat Format => ImportFormat.MusicXml;
    public IReadOnlyList<string> FileExtensions => [".xml", ".musicxml", ".mxl"];

    public MusicXmlImporter(ILogger<MusicXmlImporter> logger) => _logger = logger;

    public async Task<Score> ImportAsync(string filePath, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(filePath);
        if (!string.Equals(Path.GetExtension(filePath), ".mxl", StringComparison.OrdinalIgnoreCase))
            return await ImportFromStreamAsync(stream, ct);

        // .mxl is a ZIP whose META-INF/container.xml names the score inside it.
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        string? inner = null;
        if (zip.GetEntry("META-INF/container.xml") is { } container)
        {
            await using var c = container.Open();
            inner = (await LoadXmlAsync(c, ct)).Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile")
                ?.Attribute("full-path")?.Value;
        }
        var entry = (inner is null ? null : zip.GetEntry(inner))
            ?? throw new InvalidDataException("The .mxl file does not contain a score");
        await using var s = entry.Open();
        return await ImportFromStreamAsync(s, ct);
    }

    public async Task<Score> ImportFromStreamAsync(Stream stream, CancellationToken ct = default)
    {
        var score = Parse(await LoadXmlAsync(stream, ct));
        _logger.LogInformation("Imported MusicXML: '{Title}' ({Parts} parts)", score.Title, score.Parts.Count);
        foreach (string warning in score.ImportWarnings) _logger.LogWarning("{Warning}", warning);
        return score;
    }

    /// <summary>Reads XML without ever fetching the DTD that MusicXML files refer to.</summary>
    private static async Task<XDocument> LoadXmlAsync(Stream stream, CancellationToken ct)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
            { Async = true, DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        return await XDocument.LoadAsync(reader, LoadOptions.None, ct);
    }

    // ── Score ─────────────────────────────────────────────────────────

    private static Score Parse(XDocument doc)
    {
        var root = doc.Root ?? throw new InvalidDataException("Empty MusicXML document");
        if (root.Name.LocalName != "score-partwise")
            throw new InvalidDataException($"Unsupported MusicXML layout '{root.Name.LocalName}' (score-partwise expected)");

        var id = root.Element("identification");
        string Creator(string type) =>
            id?.Elements("creator").FirstOrDefault(e => (string?)e.Attribute("type") == type)?.Value ?? string.Empty;

        var score = new Score
        {
            Title     = root.Element("work")?.Element("work-title")?.Value ?? root.Element("movement-title")?.Value ?? "Untitled",
            Subtitle  = root.Elements("credit").FirstOrDefault(c => c.Element("credit-type")?.Value == "subtitle")
                            ?.Element("credit-words")?.Value ?? string.Empty,
            Composer  = Creator("composer"),
            Lyricist  = Creator("lyricist"),
            Arranger  = Creator("arranger"),
            Copyright = id?.Element("rights")?.Value ?? string.Empty
        };
        string? software = id?.Element("encoding")?.Element("software")?.Value;
        bool legacy = software == LegacySoftwareName;
        // Other programs mark every line of *their* page as a break; obeying that on our page
        // size would leave stubby lines, so only our own files keep theirs.
        bool keepLineBreaks = software == MusicXmlExporter.SoftwareName;
        var losses = new Losses();

        foreach (var info in root.Element("part-list")?.Elements("score-part") ?? [])
        {
            var partEl = root.Elements("part").FirstOrDefault(p => (string?)p.Attribute("id") == (string?)info.Attribute("id"));
            if (partEl is null) continue;

            string name = info.Element("part-name")?.Value ?? "Part";
            var part = new Part
            {
                Name = name,
                ShortName = info.Element("part-abbreviation")?.Value ?? name[..Math.Min(4, name.Length)],
                OrderIndex = score.Parts.Count
            };
            int staffCount = partEl.Descendants("staves").Concat(partEl.Descendants("staff"))
                .Select(e => ParseInt(e.Value, 1)).DefaultIfEmpty(1).Max();
            int program = Math.Clamp(ParseInt(info.Element("midi-instrument")?.Element("midi-program")?.Value, 1) - 1, 0, 127);
            for (int i = 0; i < Math.Max(1, staffCount); i++)
                part.Staves.Add(new Staff
                {
                    Name = name,
                    Instrument = new Instrument
                    {
                        Name = info.Element("score-instrument")?.Element("instrument-name")?.Value ?? name,
                        ShortName = part.ShortName, MidiProgram = program
                    }
                });
            if (part.Staves.Count == 2)
            {
                part.Staves[0].IsGrandStaffTop = true;
                part.Staves[0].LinkedStaffId = part.Staves[1].Id;
                part.Staves[1].LinkedStaffId = part.Staves[0].Id;
            }
            new PartReader(score, part, isFirstPart: score.Parts.Count == 0, legacy, ownFile: keepLineBreaks, losses).Read(partEl);
            score.Parts.Add(part);
        }
        if (score.Parts.Count == 0) throw new InvalidDataException("The file contains no parts");

        losses.Report(score.ImportWarnings);
        return score;
    }

    /// <summary>Counts what had to be simplified.</summary>
    private sealed class Losses
    {
        public int Voices, Tuplets, Graces;

        public void Report(List<string> warnings)
        {
            if (Voices  > 0) warnings.Add($"{Voices} note(s) in a third or fourth voice were left out");
            if (Tuplets > 0) warnings.Add($"{Tuplets} tuplet note(s) were rounded to plain note values");
            if (Graces  > 0) warnings.Add($"{Graces} grace note(s) were left out");
        }
    }

    // ── Part ──────────────────────────────────────────────────────────

    /// <summary>A note with its position in the measure, before it goes into one of the two voices.</summary>
    private sealed record Timed(int Start, int End, string Voice, Note Note)
    {
        /// <summary>The written length of a tuplet note, e.g. a triplet eighth.</summary>
        public Duration? Tuplet { get; init; }
        public bool StartsTuplet { get; init; }
        public bool EndsTuplet { get; init; }
        public List<(string Number, bool Start, CurveDirection Direction)> Slurs { get; } = [];
    }

    /// <summary>Reads one part, carrying state from measure to measure.</summary>
    private sealed class PartReader(Score score, Part part, bool isFirstPart, bool legacy, bool ownFile, Losses losses)
    {
        private int _divisions = 1;
        private TimeSignature _time = TimeSignature.Common;
        private readonly Dictionary<(int Staff, string Number), (Guid Note, Measure Measure, CurveDirection Direction)> _openSlurs = new();
        private readonly Dictionary<int, (int Measure, int Tick, HairpinType Type)> _openWedges = new();
        // A clef written at the end of a bar belongs to the next one.
        private readonly Dictionary<int, Clef> _pendingClefs = new();

        // Not rounded: the parts of a triplet must still add up to its beat.
        private double Ticks(string? divisions) =>
            double.TryParse(divisions, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
                ? d * Duration.Quarter.Ticks / _divisions : 0;

        private static int Nearest(double ticks) => (int)Math.Round(ticks);

        public void Read(XElement partEl)
        {
            FindMainVoices(partEl);
            int number = 0;
            foreach (var measureEl in partEl.Elements("measure")) ReadMeasure(measureEl, ++number);
        }

        private void ReadMeasure(XElement measureEl, int number)
        {
            var measures = part.Staves.Select(_ => new Measure
            {
                Number = number, TimeSignature = _time, IsPickup = (string?)measureEl.Attribute("implicit") == "yes"
            }).ToList();
            if (ownFile && (string?)measureEl.Element("print")?.Attribute("new-system") == "yes")
                foreach (var m in measures) m.StartsNewLine = true;
            foreach (var (staff, clef) in _pendingClefs) measures[staff].ClefChange = clef;
            _pendingClefs.Clear();
            for (int s = 0; s < measures.Count; s++) part.Staves[s].Measures.Add(measures[s]);

            var timed = part.Staves.Select(_ => new List<Timed>()).ToList();
            Timed? last = null;
            double position = 0;

            foreach (var el in measureEl.Elements())
                switch (el.Name.LocalName)
                {
                    case "attributes": ReadAttributes(el, measures, Nearest(position)); break;
                    case "backup":     position = Math.Max(0, position - Ticks(el.Element("duration")?.Value)); break;
                    case "forward":    position += Ticks(el.Element("duration")?.Value); break;
                    case "direction":  ReadDirection(el, measures, Nearest(position)); break;
                    case "barline":    ReadBarline(el, measures); break;
                    case "note":       last = ReadNote(el, timed, last, ref position); break;
                }

            foreach (var m in measures) m.Endings = _openEnding;
            if (_endingStops) (_openEnding, _endingStops) = ([], false);

            for (int s = 0; s < measures.Count; s++) BuildVoices(s, measures[s], timed[s]);
        }

        private int StaffOf(XElement el) => Math.Clamp(ParseInt(el.Element("staff")?.Value, 1) - 1, 0, part.Staves.Count - 1);

        private void ReadAttributes(XElement el, List<Measure> measures, int position)
        {
            bool first = measures[0].Number == 1;
            if (el.Element("divisions") is { } div) _divisions = Math.Max(1, ParseInt(div.Value, 1));

            if (el.Element("time") is { } time && time.Element("beats") is { } beats)
            {
                // "3+2" style meters are read as their sum.
                int num = beats.Value.Split('+').Sum(b => ParseInt(b, 0));
                int den = ParseInt(time.Element("beat-type")?.Value, 4);
                if (num > 0 && den > 0) _time = new TimeSignature(num, den);
                foreach (var m in measures) m.TimeSignature = _time;
                if (first && isFirstPart) score.InitialTimeSignature = _time;
            }

            if (el.Element("key")?.Element("fifths") is { } fifths)
            {
                var key = new KeySignature(Math.Clamp(ParseInt(fifths.Value, 0), -7, 7),
                    el.Element("key")!.Element("mode")?.Value == "minor" ? Mode.Minor : Mode.Major);
                foreach (var m in measures) m.KeySignatureChange = key;
                if (first && isFirstPart) score.InitialKeySignature = key;
            }

            foreach (var clefEl in el.Elements("clef"))
            {
                int staff = ParseInt((string?)clefEl.Attribute("number"), 1) - 1;
                if (staff < 0 || staff >= measures.Count) continue;
                var clef = ParseClef(clefEl);
                if (position > 0) _pendingClefs[staff] = clef;
                else if (first) part.Staves[staff].DefaultClef = clef;
                else measures[staff].ClefChange = clef;
            }
        }

        private static Clef ParseClef(XElement el)
        {
            int shift = ParseInt(el.Element("clef-octave-change")?.Value, 0);
            int line  = ParseInt(el.Element("line")?.Value, 0);
            var clef = el.Element("sign")?.Value switch
            {
                "F" => Clef.Bass,
                "C" => line == Clef.Tenor.StaffLine ? Clef.Tenor : Clef.Alto,
                "percussion" => Clef.Percussion,
                _ => Clef.Treble
            };
            return clef with { OctaveShift = shift };
        }

        private Timed? ReadNote(XElement el, List<List<Timed>> timed, Timed? last, ref double position)
        {
            if (el.Element("grace") is not null || el.Element("cue") is not null) { losses.Graces++; return last; }

            var pitch = ParsePitch(el.Element("pitch"));
            if (el.Element("chord") is not null)
            {
                if (pitch is { } tone) last?.Note.ChordNotes.Add(tone);
                return last;
            }

            double from = position;
            position += Ticks(el.Element("duration")?.Value);
            int start = Nearest(from), ticks = Nearest(position) - start;

            var type = MusicXmlNames.NoteTypeOf(el.Element("type")?.Value);
            Duration? tuplet = null;
            if (el.Element("time-modification") is { } modification)
            {
                var ratio = new TupletRatio(ParseInt(modification.Element("actual-notes")?.Value, 0),
                    ParseInt(modification.Element("normal-notes")?.Value, 0));
                // Without a readable type or ratio the length alone is used, rounded.
                if (ratio.IsTuplet) tuplet = new Duration(type ?? default, el.Elements("dot").Count(), ratio);
                else tuplet = default(Duration);
            }
            else if (type is { } value && pitch is not null)
                // The written value is exact; <duration> may be rounded by its divisions.
                ticks = new Duration(value, el.Elements("dot").Count()).Ticks;

            // A bar-long rest is how an empty measure is written.
            if (pitch is null && (string?)el.Element("rest")?.Attribute("measure") == "yes") return last;

            var note = new Note { Pitch = pitch };
            if (double.TryParse((string?)el.Attribute("dynamics"), NumberStyles.Float, CultureInfo.InvariantCulture, out double loudness))
                note.Velocity = Math.Clamp((int)Math.Round(loudness / 100 * MusicXmlExporter.ForteVelocity), 1, 127);
            note.Hand = el.Element("play")?.Elements("other-play")
                .FirstOrDefault(p => (string?)p.Attribute("type") == "hand")?.Value switch
            {
                "right" => Hand.Right, "left" => Hand.Left, _ => Hand.Unassigned
            };
            foreach (var lyric in el.Elements("lyric"))
                if (lyric.Element("text")?.Value is { } text)
                    note.Lyrics.Add(new Lyric
                    {
                        NoteId = note.Id, Text = text, Verse = ParseInt((string?)lyric.Attribute("number"), 1),
                        Syllable = Enum.TryParse(lyric.Element("syllabic")?.Value, true, out LyricSyllable syllable)
                            ? syllable : LyricSyllable.Single
                    });

            var notations = el.Elements("notations").ToList();
            bool TupletMark(string edge) => notations.Elements("tuplet").Any(t => (string?)t.Attribute("type") == edge);
            var result = new Timed(start, start + ticks, VoiceOf(el), note)
                { Tuplet = tuplet, StartsTuplet = TupletMark("start"), EndsTuplet = TupletMark("stop") };
            note.IsTiedTo = el.Elements("tie").Concat(notations.Elements("tied")).Any(t => (string?)t.Attribute("type") == "start");
            note.Fingering = ParseInt(notations.Descendants("fingering").FirstOrDefault()?.Value, 0);
            note.Articulation = notations.Descendants().Select(n => MusicXmlNames.ArticulationOf(n.Name.LocalName))
                .FirstOrDefault(a => a != Articulation.None);
            foreach (var slur in notations.Elements("slur"))
                if ((string?)slur.Attribute("type") is "start" or "stop")
                    result.Slurs.Add(((string?)slur.Attribute("number") ?? "1", (string?)slur.Attribute("type") == "start",
                        (string?)slur.Attribute("placement") switch
                        {
                            "above" => CurveDirection.Up, "below" => CurveDirection.Down, _ => CurveDirection.Auto
                        }));

            timed[StaffOf(el)].Add(result);
            return result;
        }

        /// <summary>For each staff, its two busiest voices by name: the first becomes voice 1.</summary>
        private readonly List<List<string>> _mainVoices = [];

        private static string VoiceOf(XElement note) => note.Element("voice")?.Value ?? "1";

        private void FindMainVoices(XElement partEl)
        {
            var notes = partEl.Elements("measure").Elements("note").Where(n => n.Element("rest") is null).ToLookup(StaffOf);
            for (int s = 0; s < part.Staves.Count; s++)
                _mainVoices.Add(notes[s].GroupBy(VoiceOf).OrderByDescending(g => g.Count()).Take(Measure.MaxVoices)
                    .Select(g => g.Key).OrderBy(name => ParseInt(name, int.MaxValue)).ToList());
        }

        /// <summary>Sorts a staff's notes into the two voices the model holds. A third voice
        /// takes the place of one that is silent in this measure, or adds to its chords and
        /// rests where they start together.</summary>
        private void BuildVoices(int staff, Measure measure, List<Timed> all)
        {
            var lines = new List<Timed>[Measure.MaxVoices];
            for (int i = 0; i < lines.Length; i++) lines[i] = [];
            var extras = new List<Timed>();
            foreach (var voice in all.GroupBy(t => t.Voice))
            {
                bool silent = voice.All(t => t.Note.IsRest);
                // Our own numbering says exactly which voice it was.
                int index = ownFile ? Math.Min((ParseInt(voice.Key, 1) - 1) % MusicXmlExporter.VoicesPerStaff, lines.Length - 1)
                    : _mainVoices[staff].IndexOf(voice.Key);
                if (index >= 0 && (ownFile || !silent || index == 0)) lines[index].AddRange(voice);
                else if (!silent) extras.AddRange(voice);
            }
            foreach (var voice in extras.GroupBy(t => t.Voice))
            {
                int free = Array.FindIndex(lines, line => line.All(t => t.Note.IsRest));
                if (free >= 0) lines[free] = voice.ToList();
                else foreach (var extra in voice.Where(t => !t.Note.IsRest)) Merge(lines, extra);
            }
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (var item in lines[i]) item.Note.Voice = i + 1;
                BuildVoice(staff, measure, i + 1, lines[i].OrderBy(t => t.Start).ToList());
            }
        }

        private void Merge(List<Timed>[] lines, Timed extra)
        {
            foreach (var line in lines)
            {
                int i = line.FindIndex(k => k.Start == extra.Start);
                if (i < 0) continue;
                var there = line[i].Note;
                if (there.IsRest && line[i].End == extra.End) { line[i] = extra; return; } // fills a rest
                if (there.IsRest) continue;
                there.ChordNotes.AddRange(extra.Note.ChordNotes.Prepend(extra.Note.Pitch!.Value)
                    .Where(p => p != there.Pitch && !there.ChordNotes.Contains(p)).ToList());
                return;
            }
            losses.Voices++;
        }

        private void BuildVoice(int staff, Measure measure, int voice, List<Timed> kept)
        {
            for (int i = 0; i < kept.Count; i++)
            {
                if (kept[i].Tuplet is not null && TupletFrom(kept, i) is { Count: > 0 } tuplet)
                {
                    NoteSequencer.PadTo(measure, tuplet[0].Start, voice);
                    var group = Guid.NewGuid();
                    foreach (var member in tuplet)
                    {
                        (member.Note.Duration, member.Note.TupletGroup) = (member.Tuplet!.Value, group);
                        measure.AddNote(member.Note);
                        ConnectSlurs(staff, measure, member, member.Note);
                    }
                    i += tuplet.Count - 1;
                    continue;
                }
                var item = kept[i];
                if (item.Tuplet is not null)
                {
                    losses.Tuplets++;
                    item = Rounded(item);
                }
                if (item.Note.IsRest) { NoteSequencer.PadTo(measure, item.End, voice); continue; }
                var end = NoteSequencer.Place(measure, item.Note, item.Start, item.End);
                if (end is null) { losses.Voices++; continue; }
                ConnectSlurs(staff, measure, item, end);
            }
        }

        /// <summary>The complete tuplet beginning at an index, or nothing if its notes do not
        /// add up to one (some were left out, or it is nested in another).</summary>
        private static List<Timed> TupletFrom(List<Timed> notes, int first)
        {
            var members = new List<Timed>();
            var ratio = notes[first].Tuplet!.Value.Tuplet;
            int written = 0, unit = int.MaxValue;
            for (int i = first; i < notes.Count; i++)
            {
                var note = notes[i];
                if (note.Tuplet is not { WrittenTicks: > 0 } duration || duration.Tuplet != ratio) break;
                if (i > first && (Math.Abs(note.Start - members[^1].End) > 1 || note.StartsTuplet)) break;
                members.Add(note);
                written += duration.WrittenTicks;
                unit = Math.Min(unit, (int)duration.Value);
                // Files need not mark where a tuplet ends; it does when its notes add up.
                bool complete = written % (ratio.Actual * unit) == 0;
                if (note.EndsTuplet || (!notes[first].StartsTuplet && complete)) return complete ? members : [];
            }
            return [];
        }

        private static Timed Rounded(Timed item)
        {
            static int Round(int t) => (int)Math.Round((double)t / TupletGrid) * TupletGrid;
            var rounded = item with { Start = Round(item.Start), End = Round(item.End) };
            return rounded;
        }

        private void ConnectSlurs(int staff, Measure measure, Timed item, Note lastPiece)
        {
            // Stops first: one note often ends a slur and starts the next.
            foreach (var (number, isStart, direction) in item.Slurs.OrderBy(s => s.Start))
            {
                if (isStart) _openSlurs[(staff, number)] = (item.Note.Id, measure, direction);
                else if (_openSlurs.Remove((staff, number), out var open))
                    open.Measure.Slurs.Add(new Slur
                    {
                        StartNoteId = open.Note, StartMeasure = open.Measure.Number,
                        EndNoteId = lastPiece.Id, EndMeasure = measure.Number, Direction = open.Direction
                    });
            }
        }

        private void ReadDirection(XElement el, List<Measure> measures, int position)
        {
            int staff = StaffOf(el);
            var measure = measures[staff];
            int tick = Math.Max(0, position + Nearest(Ticks(el.Element("offset")?.Value)));
            var types = el.Elements("direction-type").Elements().ToList();

            foreach (var mark in types.Where(t => t.Name.LocalName == "dynamics").Elements())
                if (Enum.TryParse(mark.Name.LocalName, true, out DynamicLevel level))
                    measure.Dynamics.Add(new Dynamic { Level = level, TickOffset = tick });

            foreach (var wedge in types.Where(t => t.Name.LocalName == "wedge"))
                ReadWedge((string?)wedge.Attribute("type"), staff, measure, tick);

            // Tempo: <sound tempo> is in quarter notes, so prefer it to the printed number.
            var metronome = types.FirstOrDefault(t => t.Name.LocalName == "metronome");
            string? bpmText = (string?)el.Element("sound")?.Attribute("tempo") ?? metronome?.Element("per-minute")?.Value;
            int? bpm = double.TryParse(bpmText, NumberStyles.Float, CultureInfo.InvariantCulture, out double b) && b >= 1
                ? (int)Math.Round(b) : null;
            if (bpm is { } tempo && isFirstPart && measure.Number == 1 && tick == 0) score.InitialTempo = tempo;

            bool hidden = legacy || (string?)metronome?.Attribute("print-object") == "no";
            var words = types.Where(t => t.Name.LocalName == "words").ToList();
            if ((bpm is not null && !hidden) || (words.Count > 0 && (string?)el.Attribute("directive") == "yes"))
                measure.TempoMarkings.Add(new TempoMarking
                    { Text = string.Join(" ", words.Select(w => w.Value)), BPM = bpm, TickOffset = tick });
            else
                foreach (var w in words)
                    measure.Annotations.Add(new TextAnnotation
                    {
                        Text = w.Value, TickOffset = tick,
                        IsBold = (string?)w.Attribute("font-weight") == "bold",
                        IsItalic = (string?)w.Attribute("font-style") == "italic"
                    });
        }

        private void ReadWedge(string? type, int staff, Measure measure, int tick)
        {
            if (type is "crescendo" or "diminuendo")
            {
                _openWedges[staff] = (measure.Number, tick, type == "crescendo" ? HairpinType.Crescendo : HairpinType.Decrescendo);
                return;
            }
            if (type != "stop" || !_openWedges.Remove(staff, out var open)) return;
            // The model stores hairpins per measure, so one crossing bar lines is split.
            for (int n = open.Measure; n <= measure.Number; n++)
            {
                if (part.Staves[staff].GetMeasure(n) is not { } m) continue;
                int from = n == open.Measure ? open.Tick : 0;
                int to   = n == measure.Number ? tick : m.TimeSignature.TicksPerMeasure;
                if (to > from) m.Hairpins.Add(new Hairpin { Type = open.Type, StartTick = from, EndTick = to });
            }
        }

        /// <summary>Numbers of the ending bracket the current measure lies under.</summary>
        private IReadOnlyList<int> _openEnding = [];
        private bool _endingStops; // the bracket ends with this measure

        private void ReadBarline(XElement el, List<Measure> measures)
        {
            if (el.Element("ending") is { } ending)
            {
                if ((string?)ending.Attribute("type") != "start") _endingStops = true;
                else _openEnding = ((string?)ending.Attribute("number") ?? "").Split(',', ' ')
                    .Select(n => ParseInt(n, 0)).Where(n => n > 0).Distinct().Order().ToList();
            }
            var repeat = el.Element("repeat");
            var type = MusicXmlNames.BarlineOf(el.Element("bar-style")?.Value, (string?)repeat?.Attribute("direction"));
            foreach (var m in measures)
            {
                if ((string?)el.Attribute("location") == "left") m.StartBarline = type;
                else m.EndBarline = type;
                m.RepeatCount = Math.Max(m.RepeatCount, ParseInt((string?)repeat?.Attribute("times"), 1));
            }
        }
    }

    // ── Values ────────────────────────────────────────────────────────

    private static int ParseInt(string? text, int fallback) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : fallback;

    private static Pitch? ParsePitch(XElement? el)
    {
        if (el is null || !Enum.TryParse(el.Element("step")?.Value, out NoteName name)) return null;
        // Quarter-tone alterations round to the nearest semitone.
        double.TryParse(el.Element("alter")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double alter);
        return new Pitch(name, (Accidental)Math.Clamp((int)Math.Round(alter), -2, 2), ParseInt(el.Element("octave")?.Value, 4));
    }
}
