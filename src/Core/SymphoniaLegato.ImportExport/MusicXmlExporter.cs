// File: MusicXmlExporter.cs
// Description: Exports a Score to MusicXML 4.0 format.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 2.3.0

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.ImportExport;

/// <summary>Exports a <see cref="Score"/> to MusicXML 4.0 format.</summary>
public sealed class MusicXmlExporter : IScoreExporter
{
    private readonly ILogger<MusicXmlExporter> _logger;

    public ExportFormat Format => ExportFormat.MusicXml;
    public string DefaultFileExtension => ".musicxml";

    public MusicXmlExporter(ILogger<MusicXmlExporter> logger) => _logger = logger;

    public async Task ExportAsync(Score score, string filePath, ExportOptions? options = null, CancellationToken ct = default)
    {
        await using var stream = File.Create(filePath);
        await ExportToStreamAsync(score, stream, options, ct);
    }

    public async Task ExportToStreamAsync(Score score, Stream stream, ExportOptions? options = null, CancellationToken ct = default)
    {
        var doc = BuildDocument(score);
        var settings = new System.Xml.XmlWriterSettings
        {
            Indent = true,
            IndentChars = "  ",
            Encoding = Encoding.UTF8,
            Async = true
        };
        await using var writer = System.Xml.XmlWriter.Create(stream, settings);
        doc.WriteTo(writer);
        _logger.LogInformation("Exported MusicXML for '{Title}'", score.Title);
    }

    /// <summary>MusicXML time units per quarter note. Divisible by 3, 5, 7 and 9, so tuplet
    /// lengths are whole numbers, and by 32 for 128th notes.</summary>
    private const int Divisions = 10080;
    /// <summary>Voice numbers reserved per staff, the numbering other notation programs use (1, 5, 9…).</summary>
    internal const int VoicesPerStaff = 4;
    /// <summary>MusicXML allows slur numbers 1–16 for slurs that overlap.</summary>
    private const int MaxSlurNumber = 16;
    /// <summary>MusicXML states loudness as a percentage of this MIDI velocity.</summary>
    internal const double ForteVelocity = 90.0;
    internal const int DefaultVelocity = 80;
    /// <summary>Written to every file; the importer recognises older files by its absence.</summary>
    internal const string SoftwareName = "Symphonia Legato";

    private static int Div(int ticks) => (int)Math.Round((double)ticks * Divisions / Duration.Quarter.Ticks);

    private static long Div(Duration duration) =>
        (long)Math.Round((double)duration.Exact * Divisions / Duration.Quarter.Exact);

    private static XElement? Optional(string name, string value) =>
        string.IsNullOrWhiteSpace(value) ? null : new XElement(name, value);

    private static XElement? Creator(string type, string name) =>
        string.IsNullOrWhiteSpace(name) ? null : new XElement("creator", new XAttribute("type", type), name);

    private static XDocument BuildDocument(Score score)
    {
        // Element order below follows the MusicXML schema; strict readers reject any other.
        var root = new XElement("score-partwise",
            new XAttribute("version", "4.0"),
            new XElement("work", new XElement("work-title", score.Title)),
            new XElement("identification",
                Creator("composer", score.Composer),
                Creator("lyricist", score.Lyricist),
                Creator("arranger", score.Arranger),
                Optional("rights", score.Copyright),
                new XElement("encoding",
                    new XElement("software", SoftwareName),
                    new XElement("encoding-date", DateTime.UtcNow.ToString("yyyy-MM-dd")))));

        if (!string.IsNullOrWhiteSpace(score.Subtitle))
            root.Add(new XElement("credit", new XAttribute("page", 1),
                new XElement("credit-type", "subtitle"),
                new XElement("credit-words", score.Subtitle)));

        root.Add(new XElement("part-list", score.Parts.Select((part, i) =>
        {
            string id = $"P{i + 1}";
            var instrument = part.Staves.FirstOrDefault()?.Instrument ?? Instrument.GrandPiano;
            return new XElement("score-part", new XAttribute("id", id),
                new XElement("part-name", part.Name),
                new XElement("part-abbreviation", part.ShortName),
                new XElement("score-instrument", new XAttribute("id", $"{id}-I1"),
                    new XElement("instrument-name", instrument.Name)),
                new XElement("midi-instrument", new XAttribute("id", $"{id}-I1"),
                    new XElement("midi-channel", i % 16 + 1),
                    new XElement("midi-program", instrument.MidiProgram + 1)));
        })));

        foreach (var (part, i) in score.Parts.Select((p, i) => (p, i)))
            root.Add(new XElement("part", new XAttribute("id", $"P{i + 1}"), BuildMeasures(score, part, isFirstPart: i == 0)));

        return new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XDocumentType("score-partwise",
                "-//Recordare//DTD MusicXML 4.0 Partwise//EN",
                "http://www.musicxml.org/dtds/partwise.dtd", null),
            root);
    }

    private static IEnumerable<XElement> BuildMeasures(Score score, Part part, bool isFirstPart)
    {
        var staves  = part.Staves;
        var numbers = staves.SelectMany(s => s.Measures).Select(m => m.Number).Distinct().OrderBy(n => n).ToList();
        // A part must have a measure to state its staves and clefs, even before any music exists.
        bool blank = numbers.Count == 0;
        if (blank) numbers.Add(1);
        var marks   = staves.Select(CollectSpans).ToList();
        TimeSignature? time = null;

        foreach (int number in numbers)
        {
            var cells = staves.Select(s => s.GetMeasure(number)
                ?? (blank ? new Measure { Number = number, TimeSignature = score.InitialTimeSignature } : null)).ToList();
            var lead  = cells.First(m => m is not null)!;
            bool first = number == numbers[0];
            var el = new XElement("measure", new XAttribute("number", number));
            if (lead.IsPickup) el.Add(new XAttribute("implicit", "yes"));
            if (lead.StartsNewLine) el.Add(new XElement("print", new XAttribute("new-system", "yes")));

            // Attributes: everything on the first measure, afterwards only what changes.
            var attributes = new XElement("attributes");
            if (first) attributes.Add(new XElement("divisions", Divisions));
            var key = cells.FirstOrDefault(m => m?.KeySignatureChange is not null)?.KeySignatureChange
                      ?? (first ? score.InitialKeySignature : null);
            if (key is { } ks)
                attributes.Add(new XElement("key", new XElement("fifths", ks.Fifths),
                    new XElement("mode", ks.Mode.ToString().ToLowerInvariant())));
            if (lead.TimeSignature != time)
                attributes.Add(new XElement("time", new XElement("beats", lead.TimeSignature.Numerator),
                    new XElement("beat-type", lead.TimeSignature.Denominator)));
            time = lead.TimeSignature;
            if (first && staves.Count > 1) attributes.Add(new XElement("staves", staves.Count));
            for (int s = 0; s < staves.Count; s++)
                if ((cells[s]?.ClefChange ?? (first ? staves[s].DefaultClef : null)) is { } clef)
                    attributes.Add(BuildClef(clef, s + 1, staves.Count));
            if (attributes.HasElements) el.Add(attributes);

            AddBarline(el, "left", lead.StartBarline, lead, EndingEdge(lead, staves[0].GetMeasure(number - 1), "start"));

            // The playback tempo; not printed, unlike a tempo marking.
            if (first && isFirstPart)
                el.Add(new XElement("direction",
                    new XElement("direction-type", new XElement("metronome", new XAttribute("print-object", "no"),
                        new XElement("beat-unit", "quarter"), new XElement("per-minute", score.InitialTempo))),
                    new XElement("sound", new XAttribute("tempo", score.InitialTempo))));

            int written = 0; // ticks written since the start of the measure
            for (int s = 0; s < staves.Count; s++)
            {
                if (cells[s] is not { } measure) continue;
                for (int voice = 1; voice <= (measure.HasTwoVoices ? Measure.MaxVoices : 1); voice++)
                {
                    if (written > 0) el.Add(new XElement("backup", new XElement("duration", Div(written))));
                    written = AddStaffContent(el, measure, voice, marks[s], s, staves.Count);
                }
            }

            AddBarline(el, "right", lead.EndBarline, lead, EndingEdge(lead, staves[0].GetMeasure(number + 1),
                lead.EndBarline is BarlineType.RepeatEnd or BarlineType.Final ? "stop" : "discontinue"));
            yield return el;
        }
    }

    /// <summary>Writes one voice of a staff, with the staff's markings in the first; returns how many ticks it covered.</summary>
    private static int AddStaffContent(XElement el, Measure measure, int voice, Spans spans, int staffIndex, int staffCount)
    {
        var where = new object?[]
        {
            new XElement("voice", staffIndex * VoicesPerStaff + voice),
            staffCount > 1 ? new XElement("staff", staffIndex + 1) : null
        };

        var directions = voice == 1 ? Directions(measure).OrderBy(d => d.Tick).ToList() : [];
        var notes = measure.In(voice);
        int next = 0;
        void WriteDirections(int upTo, int position)
        {
            for (; next < directions.Count && directions[next].Tick <= upTo; next++)
            {
                var (tick, type, attribute, sound) = directions[next];
                el.Add(new XElement("direction", attribute, new XAttribute("placement", type.Name == "words" ? "above" : "below"),
                    new XElement("direction-type", type),
                    tick != position ? new XElement("offset", Div(tick - position)) : null,
                    where, sound));
            }
        }

        int end = measure.TimeSignature.TicksPerMeasure;
        if (notes.Count == 0)
        {
            WriteDirections(int.MaxValue, 0);
            el.Add(new XElement("note", new XElement("rest", new XAttribute("measure", "yes")),
                new XElement("duration", Div(end)), where));
            return end;
        }

        foreach (var note in notes)
        {
            WriteDirections(note.TickOffset, note.TickOffset);
            var tuplet = note.TupletGroup is { } group ? measure.TupletOf(group) : [];
            var edge = tuplet.Count == 0 ? default : (Starts: tuplet[0] == note, Ends: tuplet[^1] == note);
            if (note.Pitch is { } root)
            {
                el.Add(BuildNote(note, root, false, spans, where, edge));
                foreach (var pitch in note.ChordNotes) el.Add(BuildNote(note, pitch, true, spans, where));
            }
            else el.Add(BuildNote(note, null, false, spans, where, edge));
        }
        int tick0 = measure.UsedIn(voice);
        WriteDirections(int.MaxValue, tick0);
        // An unfinished measure still has to last its full length for other programs.
        if (tick0 < end) el.Add(new XElement("forward", new XElement("duration", Div(end - tick0)), where));
        return Math.Max(tick0, end);
    }

    /// <summary>Everything that hangs above or below the staff at some tick.</summary>
    private static IEnumerable<(int Tick, XElement Type, XAttribute? Attribute, XElement? Sound)> Directions(Measure measure)
    {
        foreach (var t in measure.TempoMarkings)
        {
            // "directive" is MusicXML's flag for tempo text, as opposed to any other words.
            var directive = new XAttribute("directive", "yes");
            var sound = t.BPM is { } bpm ? new XElement("sound", new XAttribute("tempo", bpm)) : null;
            yield return (t.TickOffset, new XElement("words", t.Text), directive, sound);
        }
        foreach (var a in measure.Annotations)
            yield return (a.TickOffset, new XElement("words",
                a.IsBold ? new XAttribute("font-weight", "bold") : null,
                a.IsItalic ? new XAttribute("font-style", "italic") : null, a.Text), null, null);
        foreach (var d in measure.Dynamics)
            yield return (d.TickOffset, new XElement("dynamics", new XElement(d.Symbol)), null, null);
        foreach (var h in measure.Hairpins)
        {
            yield return (h.StartTick, new XElement("wedge",
                new XAttribute("type", h.Type == HairpinType.Crescendo ? "crescendo" : "diminuendo")), null, null);
            yield return (h.EndTick, new XElement("wedge", new XAttribute("type", "stop")), null, null);
        }
    }

    // ── Slurs and ties ────────────────────────────────────────────────

    private sealed record Spans(ILookup<Guid, XElement> Slurs, IReadOnlySet<Guid> TieStarts, IReadOnlySet<Guid> TieStops,
        IReadOnlyDictionary<Guid, IReadOnlySet<int>> Neighbours);

    /// <summary>Resolves which notes start and stop a slur or tie, across bar lines.</summary>
    private static Spans CollectSpans(Staff staff)
    {
        var order = staff.Measures.OrderBy(m => m.Number).SelectMany(m => m.Notes).ToList(); // as they are written
        var index = order.Select((n, i) => (n.Id, i)).ToDictionary(t => t.Id, t => t.i);

        var slurs = new List<(Guid Note, XElement Element)>();
        var busyUntil = new int[MaxSlurNumber + 1];
        Array.Fill(busyUntil, -1);
        foreach (var slur in staff.Measures.SelectMany(m => m.Slurs)
                     .Where(s => index.ContainsKey(s.StartNoteId) && index.ContainsKey(s.EndNoteId) && s.StartNoteId != s.EndNoteId)
                     .OrderBy(s => index[s.StartNoteId]))
        {
            int start = index[slur.StartNoteId], end = index[slur.EndNoteId];
            int number = Enumerable.Range(1, MaxSlurNumber).FirstOrDefault(n => busyUntil[n] < start);
            if (number == 0) continue; // more simultaneous slurs than the format can express
            busyUntil[number] = end;
            slurs.Add((slur.StartNoteId, new XElement("slur", new XAttribute("type", "start"), new XAttribute("number", number),
                slur.Direction == CurveDirection.Auto ? null
                    : new XAttribute("placement", slur.Direction == CurveDirection.Up ? "above" : "below"))));
            slurs.Add((slur.EndNoteId, new XElement("slur", new XAttribute("type", "stop"), new XAttribute("number", number))));
        }

        HashSet<Guid> starts = [], stops = [];
        var neighbours = new Dictionary<Guid, IReadOnlySet<int>>();
        var voices = order.OrderBy(n => n.Voice).ToList(); // a tie goes to the next note of the same voice
        for (int i = 0; i + 1 < voices.Count; i++)
        {
            var (a, b) = (voices[i], voices[i + 1]);
            if (a.Voice != b.Voice || !a.IsTiedTo || a.Pitch is not { } pa || b.Pitch is not { } pb || pa.MidiNumber != pb.MidiNumber) continue;
            starts.Add(a.Id);
            stops.Add(b.Id);
            neighbours[a.Id] = b.ChordNotes.Append(pb).Select(p => p.MidiNumber).ToHashSet();
        }
        return new Spans(slurs.ToLookup(s => s.Note, s => s.Element), starts, stops, neighbours);
    }

    // ── Elements ──────────────────────────────────────────────────────

    private static XElement BuildNote(Note note, Pitch? pitch, bool isChordTone, Spans spans, object?[] where,
        (bool Starts, bool Ends) tuplet = default)
    {
        // Within a chord, only pitches that the next chord repeats are tied.
        bool tieStart = pitch is { } p1 && spans.TieStarts.Contains(note.Id) && spans.Neighbours[note.Id].Contains(p1.MidiNumber);
        bool tieStop  = pitch is not null && !isChordTone && spans.TieStops.Contains(note.Id);

        var notations = new XElement("notations");
        if (tieStop)  notations.Add(new XElement("tied", new XAttribute("type", "stop")));
        if (tieStart) notations.Add(new XElement("tied", new XAttribute("type", "start")));
        if (!isChordTone)
        {
            if (tuplet.Starts) notations.Add(new XElement("tuplet", new XAttribute("type", "start")));
            if (tuplet.Ends)   notations.Add(new XElement("tuplet", new XAttribute("type", "stop")));
            notations.Add(spans.Slurs[note.Id]);
            if (MusicXmlNames.ArticulationPath(note.Articulation) is { } path)
                notations.Add(Enumerable.Reverse(path).Aggregate((XElement?)null, (inner, name) => new XElement(name, inner)));
            if (note.Fingering > 0) notations.Add(new XElement("technical", new XElement("fingering", note.Fingering)));
        }

        return new XElement("note",
            note.Velocity != DefaultVelocity && pitch is not null
                ? new XAttribute("dynamics", (note.Velocity / ForteVelocity * 100).ToString("0.##", CultureInfo.InvariantCulture)) : null,
            isChordTone ? new XElement("chord") : null,
            pitch is { } p
                ? new XElement("pitch", new XElement("step", p.Name.ToString()),
                    p.Accidental != Accidental.Natural ? new XElement("alter", (int)p.Accidental) : null,
                    new XElement("octave", p.Octave))
                : new XElement("rest"),
            new XElement("duration", Div(note.Duration)),
            tieStop  ? new XElement("tie", new XAttribute("type", "stop"))  : null,
            tieStart ? new XElement("tie", new XAttribute("type", "start")) : null,
            where[0],
            new XElement("type", MusicXmlNames.NoteType(note.Duration.Value)),
            Enumerable.Range(0, note.Duration.Dots).Select(_ => new XElement("dot")),
            note.Duration.Tuplet is { IsTuplet: true } ratio
                ? new XElement("time-modification", new XElement("actual-notes", ratio.Actual), new XElement("normal-notes", ratio.Normal)) : null,
            where[1],
            notations.HasElements ? notations : null,
            isChordTone ? null : note.Lyrics.Select(l => new XElement("lyric", new XAttribute("number", l.Verse),
                new XElement("syllabic", l.Syllable.ToString().ToLowerInvariant()), new XElement("text", l.Text))),
            // No standard element says which hand plays; this is the format's extension point.
            isChordTone || note.Hand == Hand.Unassigned ? null
                : new XElement("play", new XElement("other-play", new XAttribute("type", "hand"), note.Hand.ToString().ToLowerInvariant())));
    }

    private static XElement BuildClef(Clef clef, int number, int staffCount) => new("clef",
        staffCount > 1 ? new XAttribute("number", number) : null,
        new XElement("sign", clef.Type switch
        {
            ClefType.Bass => "F", ClefType.Alto or ClefType.Tenor => "C", ClefType.Percussion => "percussion", _ => "G"
        }),
        clef.Type == ClefType.Percussion ? null : new XElement("line", clef.StaffLine),
        clef.OctaveShift != 0 ? new XElement("clef-octave-change", clef.OctaveShift) : null);

    /// <summary>The start or end of a first/second-ending bracket, or null if the measure on
    /// that side continues the same bracket.</summary>
    private static XElement? EndingEdge(Measure measure, Measure? neighbour, string type) =>
        measure.Endings.Count == 0 || neighbour?.Endings.SequenceEqual(measure.Endings) == true ? null
            : new XElement("ending", new XAttribute("number", string.Join(", ", measure.Endings)), new XAttribute("type", type));

    private static void AddBarline(XElement measureEl, string location, BarlineType type, Measure measure, XElement? ending)
    {
        if (type == BarlineType.Single && ending is null) return; // the default, never written
        var (style, repeat) = type == BarlineType.Single ? (null, null) : MusicXmlNames.Barline(type);
        measureEl.Add(new XElement("barline", new XAttribute("location", location),
            style is null ? null : new XElement("bar-style", style), ending,
            repeat is null ? null : new XElement("repeat", new XAttribute("direction", repeat),
                measure.RepeatCount > 1 && repeat == "backward" ? new XAttribute("times", measure.RepeatCount) : null)));
    }
}
