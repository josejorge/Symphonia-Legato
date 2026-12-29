// File: LayoutEngine.cs
// Description: Computes proportional score layout — longer notes get more horizontal space — producing the LayoutResult tree ScoreCanvas renders.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 2.4.0

using Microsoft.Extensions.Logging;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.LayoutEngine;

/// <summary>
/// Proportional layout engine.
/// Computes pixel positions for every notational element. All sizes are expressed in
/// staff spaces (the gap between two staff lines) so zooming never changes line breaks.
/// Notes that sound together share one X across every staff of the system.
/// </summary>
public sealed partial class LayoutEngine : ILayoutEngine
{
    private readonly ILogger<LayoutEngine> _logger;

    private const double LineSpacing     = 10.0;  // px per staff space at zoom 1, 96 DPI
    private const double ScreenDpi       = 96.0;

    // All of the following are in staff spaces.
    private const double StaffHeight     = 4.0;
    private const double StaffGap        = 7.0;   // room for middle C and dynamics between hands
    private const double StemLength      = 3.5;
    private const double MinBeamedStem   = 2.5;
    private const double NoteHeadRx      = 0.6;   // the stem overlaps the notehead edge (0.65)
    private const double ClefWidth       = 3.2;
    private const double KeySigWidth     = 1.0;   // per accidental
    private const double TimeSigWidth    = 2.3;
    private const double HeaderPadding   = 0.7;
    private const double NoteLeadIn      = 1.2;   // before the first notehead
    private const double AccidentalWidth = 1.0;
    private const double QuarterWidth    = 3.4;
    private const double MinNoteWidth    = 1.9;
    private const double MinMeasureWidth = 9.0;
    private const double BeamThickness   = 0.45;
    private const double BeamSpacing     = 0.75;
    private const double MaxBeamSlope    = 1.0;   // rise over the whole beam
    private const double TitleHeight     = 6.0;
    private const double LowNoteRoom     = 1.6;   // from a low note down to a dynamic…
    private const double LowMarkRoom     = 2.4;   // …and from an articulation under it
    private const double LowStemRoom     = 0.6;   // …and from the end of a stem
    private const double RepeatEndRoom   = 1.0;   // extra space before a closing repeat sign
    private const double TupletGap       = 1.2;   // from the notes or staff to a tuplet number
    private const double TupletMarkRoom  = 1.5;   // an articulation between note and number
    private const double SpacingExponent = 0.6;   // a half note is ~1.5x, not 2x, a quarter

    public LayoutEngine(ILogger<LayoutEngine> logger) => _logger = logger;

    public LayoutResult ComputeLayout(Score score, LayoutOptions options)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();

        // One scale for page *and* music; they used to diverge at any DPI but 96.
        double scale  = options.Zoom * options.DPI / ScreenDpi;
        double sp     = LineSpacing * scale;
        double pageW  = score.PageWidthMm  * ScreenDpi / 25.4 * scale;
        double pageH  = score.PageHeightMm * ScreenDpi / 25.4 * scale;
        double margin = options.PageMarginPx * scale;

        var contexts = BuildContexts(score);
        var numbers  = contexts.Keys.Select(k => k.Measure).Distinct().OrderBy(n => n).ToList();
        var spacing  = numbers.ToDictionary(n => n, n => SpaceColumns(score, contexts, n));
        var systems  = BreakIntoSystems(score, contexts, spacing, numbers, (pageW - 2 * margin) / sp, options);
        var pages    = Paginate(score, contexts, spacing, systems, pageW, pageH, margin, sp, scale, options);

        sw.Stop();
        _logger.LogDebug("Layout: {Pages} pages in {Ms}ms", pages.Count, sw.ElapsedMilliseconds);
        return new LayoutResult { Pages = pages, ComputationTime = sw.Elapsed };
    }

    public LayoutResult ComputePageLayout(Score score, LayoutOptions options, int pageNumber)
    {
        var full = ComputeLayout(score, options);
        var page = full.Pages.FirstOrDefault(p => p.PageNumber == pageNumber);
        return new LayoutResult
        {
            Pages = page is not null ? [page] : [],
            ComputationTime = full.ComputationTime
        };
    }

    // ── Clef / key / meter in force ───────────────────────────────────

    /// <summary>What applies in one measure of one staff, inherited values included.</summary>
    private sealed record Context(Measure? Source, Clef Clef, KeySignature Key, TimeSignature Time,
        bool ClefChanged, bool KeyChanged, bool TimeChanged, int CancelledFifths);

    private static Dictionary<(Guid Staff, int Measure), Context> BuildContexts(Score score)
    {
        var staves  = score.Parts.SelectMany(p => p.Staves).ToList();
        var numbers = staves.SelectMany(s => s.Measures).Select(m => m.Number).Distinct().OrderBy(n => n).ToList();
        var result  = new Dictionary<(Guid, int), Context>();

        foreach (var staff in staves)
        {
            var byNumber = staff.Measures.GroupBy(m => m.Number).ToDictionary(g => g.Key, g => g.First());
            var clef = staff.DefaultClef;
            var key  = score.InitialKeySignature;
            TimeSignature? time = null;

            foreach (int number in numbers)
            {
                byNumber.TryGetValue(number, out var measure);
                var newClef = measure?.ClefChange ?? clef;
                var newKey  = measure?.KeySignatureChange ?? key;
                var newTime = measure?.TimeSignature ?? time ?? score.InitialTimeSignature;

                result[(staff.Id, number)] = new Context(measure, newClef, newKey, newTime,
                    // The first measure states clef and key; it does not change them.
                    ClefChanged: time is not null && newClef != clef,
                    KeyChanged:  time is not null && newKey.Fifths != key.Fifths,
                    TimeChanged: newTime != time, // also true for the very first measure
                    CancelledFifths: time is not null && newKey.Fifths == 0 ? key.Fifths : 0);
                (clef, key, time) = (newClef, newKey, newTime);
            }
        }
        return result;
    }

    private static (double Clef, double Key, double Time) HeaderWidths(Context c, bool systemStart)
    {
        int accidentals = systemStart || c.KeyChanged
            ? Math.Abs(c.Key.Fifths != 0 ? c.Key.Fifths : c.KeyChanged ? c.CancelledFifths : 0) : 0;
        return (systemStart || c.ClefChanged ? ClefWidth : 0,
                accidentals > 0 ? accidentals * KeySigWidth + HeaderPadding : 0,
                c.TimeChanged ? TimeSigWidth : 0);
    }

    // ── Horizontal spacing ────────────────────────────────────────────

    /// <summary>Note columns of one measure across all staves, in staff spaces from the
    /// start of the note area. The last entry is the end of the measure.</summary>
    private static List<(int Tick, double X)> SpaceColumns(Score score,
        Dictionary<(Guid Staff, int Measure), Context> contexts, int number)
    {
        var cells = score.Parts.SelectMany(p => p.Staves).Select(s => contexts[(s.Id, number)]).ToList();
        var notes = cells.Where(c => c.Source is not null).SelectMany(c => c.Source!.Notes).ToList();
        // An over-full measure (from a foreign file) is compressed, not spilled over the bar line.
        int end = Math.Max(cells.Max(c => c.Time.TicksPerMeasure),
            notes.Count > 0 ? notes.Max(n => n.TickOffset + n.Duration.Ticks) : 0);

        var withAccidental = notes.Where(n => n.ShowAccidental || n.ChordShowAccidentals.Contains(true))
            .Select(n => n.TickOffset).ToHashSet();
        var twoVoices = cells.Where(c => c.Source?.HasTwoVoices == true).Select(c => VoicePlaces(c.Source!, c.Clef)).ToList();
        double Extra(int tick, Func<VoicePlace, double> room) =>
            twoVoices.SelectMany(places => places.Values).Where(p => p.Tick == tick).Select(room).DefaultIfEmpty(0).Max();
        var ticks = notes.Select(n => n.TickOffset).Append(0).Where(t => t < end).Distinct().OrderBy(t => t).ToList();

        var columns = new List<(int, double)>();
        double x = NoteLeadIn + (cells.Any(c => c.Source?.StartBarline == BarlineType.RepeatStart) ? Engraving.RepeatSignWidth : 0);
        for (int i = 0; i < ticks.Count; i++)
        {
            if (withAccidental.Contains(ticks[i])) x += AccidentalWidth + Extra(ticks[i], p => p.Accidental);
            columns.Add((ticks[i], x));
            int length = (i + 1 < ticks.Count ? ticks[i + 1] : end) - ticks[i];
            x += Extra(ticks[i], p => p.Head) + Math.Max(MinNoteWidth, QuarterWidth * Math.Pow(length / 1024.0, SpacingExponent));
        }
        if (cells.Any(c => c.Source?.EndBarline == BarlineType.RepeatEnd)) x += RepeatEndRoom;
        columns.Add((end, notes.Count == 0 ? Math.Max(x, MinMeasureWidth) : x));
        return columns;
    }

    private static double MeasureWidth(Score score, Dictionary<(Guid Staff, int Measure), Context> contexts,
        Dictionary<int, List<(int Tick, double X)>> spacing, int number, bool systemStart) =>
        HeaderWidth(score, contexts, number, systemStart) + spacing[number][^1].X;

    /// <summary>Every staff reserves the widest header so the note columns stay aligned.</summary>
    private static double HeaderWidth(Score score, Dictionary<(Guid Staff, int Measure), Context> contexts,
        int number, bool systemStart) =>
        score.Parts.SelectMany(p => p.Staves)
            .Select(s => HeaderWidths(contexts[(s.Id, number)], systemStart))
            .Max(h => h.Clef + h.Key + h.Time) is var w and > 0 ? w + HeaderPadding : 0;

    // ── Systems and pages ─────────────────────────────────────────────

    private static List<List<int>> BreakIntoSystems(Score score,
        Dictionary<(Guid Staff, int Measure), Context> contexts,
        Dictionary<int, List<(int Tick, double X)>> spacing,
        List<int> numbers, double usableWidth, LayoutOptions options)
    {
        if (options.MeasuresPerSystemHint > 0)
            return numbers.Chunk(options.MeasuresPerSystemHint).Select(c => c.ToList()).ToList();

        var systems = new List<List<int>>();
        var current = new List<int>();
        double width = 0;
        foreach (int number in numbers)
        {
            double w = MeasureWidth(score, contexts, spacing, number, current.Count == 0);
            // A line ends when it is full, or where the user asked for a new one.
            bool forced = score.Parts.SelectMany(p => p.Staves)
                .Any(s => contexts[(s.Id, number)].Source?.StartsNewLine == true);
            if (current.Count > 0 && (forced || width + w > usableWidth))
            {
                systems.Add(current);
                current = [];
                width = 0;
                w = MeasureWidth(score, contexts, spacing, number, true);
            }
            current.Add(number);
            width += w;
        }
        if (current.Count > 0) systems.Add(current);
        return systems;
    }

    private static List<RenderedPage> Paginate(Score score,
        Dictionary<(Guid Staff, int Measure), Context> contexts,
        Dictionary<int, List<(int Tick, double X)>> spacing, List<List<int>> systems,
        double pageW, double pageH, double margin, double sp, double scale, LayoutOptions options)
    {
        var pages = new List<RenderedPage>();
        var current = new List<RenderedSystem>();
        int staffCount = score.Parts.Sum(p => p.Staves.Count);
        double systemHeight = (staffCount * StaffHeight + (staffCount - 1) * StaffGap) * sp;
        double advance = systemHeight + options.SystemSpacingPx * scale + 2 * sp;

        bool hasTitle = !string.IsNullOrWhiteSpace(score.Title + score.Subtitle + score.Composer);
        double y = margin + (hasTitle ? TitleHeight * sp : 0);

        void FlushPage()
        {
            bool first = pages.Count == 0;
            pages.Add(new RenderedPage
            {
                PageNumber = pages.Count + 1, WidthPx = pageW, HeightPx = pageH, StaffSpace = sp,
                TitleY   = margin * 0.6,
                Title    = first ? score.Title : string.Empty,
                Subtitle = first ? score.Subtitle : string.Empty,
                Composer = first ? score.Composer : string.Empty,
                Systems  = current
            });
            current = [];
            y = margin + sp * 2;
        }

        foreach (var numbers in systems)
        {
            if (current.Count > 0 && y + systemHeight > pageH - margin) FlushPage();
            current.Add(BuildSystem(score, contexts, spacing, numbers, margin, y, pageW - 2 * margin, systemHeight, sp));
            y += advance;
        }
        if (current.Count > 0) FlushPage();
        return pages;
    }

    private static RenderedSystem BuildSystem(Score score,
        Dictionary<(Guid Staff, int Measure), Context> contexts,
        Dictionary<int, List<(int Tick, double X)>> spacing, List<int> numbers,
        double x, double y, double width, double height, double sp)
    {
        // Stretch only the note areas to fill the line; headers keep their size.
        var headers = numbers.Select((n, i) => HeaderWidth(score, contexts, n, i == 0) * sp).ToList();
        double natural = numbers.Sum(n => spacing[n][^1].X) * sp;
        double stretch = Math.Max(0.1, (width - headers.Sum()) / natural);

        var staves = new List<RenderedStaff>();
        double staffY = y;
        foreach (var (staff, joinsNext) in score.Parts.SelectMany(p => p.Staves.Select((s, i) => (s, i + 1 < p.Staves.Count))))
        {
            var measures = new List<RenderedMeasure>();
            var curves   = new List<List<RenderedSlur>>(); // parallel to measures; filled below
            double mx = x;
            for (int i = 0; i < numbers.Count; i++)
            {
                int n = numbers[i];
                double w = headers[i] + spacing[n][^1].X * sp * stretch;
                var list = new List<RenderedSlur>();
                measures.Add(BuildMeasure(contexts[(staff.Id, n)], n, mx, staffY, w, headers[i], sp, stretch,
                    spacing[n], i == 0, list,
                    staves.Count == 0 ? EndingOver(contexts, staff.Id, n) : null,
                    followsRepeat: i > 0 && contexts[(staff.Id, numbers[i - 1])].Source?.EndBarline == BarlineType.RepeatEnd));
                curves.Add(list);
                mx += w;
            }
            AddSlursAndTies(staff, measures, curves, sp);
            staves.Add(new RenderedStaff { StaffId = staff.Id, Y = staffY, Height = StaffHeight * sp, JoinsNext = joinsNext, Measures = measures });
            staffY += (StaffHeight + StaffGap) * sp;
        }

        return new RenderedSystem
        {
            X = x, Y = y, Width = width, Height = height,
            FirstMeasure = numbers[0], LastMeasure = numbers[^1], Staves = staves
        };
    }

    /// <summary>The piece of a first/second-ending bracket above a measure, if any.</summary>
    private static RenderedEnding? EndingOver(Dictionary<(Guid Staff, int Measure), Context> contexts, Guid staff, int number)
    {
        IReadOnlyList<int> At(int n) => contexts.TryGetValue((staff, n), out var c) ? c.Source?.Endings ?? [] : [];
        var here = At(number);
        if (here.Count == 0) return null;
        return new RenderedEnding(string.Join(", ", here.Select(n => $"{n}.")),
            IsFirst: !At(number - 1).SequenceEqual(here), IsLast: !At(number + 1).SequenceEqual(here),
            IsClosed: contexts[(staff, number)].Source?.EndBarline is BarlineType.RepeatEnd or BarlineType.Final);
    }

    // ── Measure ───────────────────────────────────────────────────────

    private static RenderedMeasure BuildMeasure(Context c, int number, double x, double y, double w,
        double headerWidth, double sp, double stretch, List<(int Tick, double X)> spacing,
        bool systemStart, List<RenderedSlur> curves, RenderedEnding? ending, bool followsRepeat)
    {
        var (clefW, keyW, timeW) = HeaderWidths(c, systemStart);
        double clefX = x + HeaderPadding * sp;
        double notesX = x + headerWidth;
        var columns = spacing.Select(col => (col.Tick, X: notesX + col.X * sp * stretch)).ToList();

        double XAt(int tick)
        {
            int i = columns.FindLastIndex(col => col.Tick <= tick);
            if (i < 0 || i == columns.Count - 1) return columns[^1].X;
            var (a, b) = (columns[i], columns[i + 1]);
            return a.X + (b.X - a.X) * (tick - a.Tick) / Math.Max(1, b.Tick - a.Tick);
        }

        var measure  = c.Source;
        var places   = measure?.HasTwoVoices == true ? VoicePlaces(measure, c.Clef) : null;
        var elements = (measure?.Notes ?? []).OrderBy(n => n.TickOffset)
            .Select(n => BuildElement(n, c.Clef, XAt(n.TickOffset), y, sp, places?[n.Id])).ToList();
        var beams = BuildBeams(elements, sp); // moves the stem ends that tuplets are placed by
        var tuplets = BuildTuplets((measure?.Notes ?? []).OrderBy(n => n.TickOffset).ToList(), elements, y, sp);
        // Dynamics go below the staff, and below any tuplet or low note with its articulation.
        double lowest = tuplets.Where(t => !t.Above).Select(t => (t.Y - y) / sp + LowNoteRoom).DefaultIfEmpty(0).Max();
        foreach (var e in elements.Where(e => !e.IsRest))
        {
            int position = e.ChordPositions.Select(p => p.StaffPosition).Append(e.StaffPosition).Min();
            double noteY = (9 - position) / 2.0;
            bool markBelow = e.Articulation != Articulation.None && e.Stem == StemDirection.Up;
            if (e is { SharesStaff: true, Voice: > 1 }) // its stem and marks point down
                lowest = Math.Max(lowest, (e.StemEndY - y) / sp + (e.Articulation != Articulation.None ? LowMarkRoom : LowStemRoom));
            lowest = Math.Max(lowest, markBelow ? Math.Max(StaffHeight, noteY) + LowMarkRoom : noteY + LowNoteRoom);
        }
        foreach (var e in elements.Where(e => e.IsRest && e.StaffPosition < 5))
            lowest = Math.Max(lowest, (9 - e.StaffPosition) / 2.0 + LowMarkRoom);
        double below = y + Math.Max(StaffHeight + 1.8, lowest) * sp;

        return new RenderedMeasure
        {
            MeasureNumber     = number,
            X = x, Width = w,
            NotesStartX       = notesX,
            NotesEndX         = x + w,
            ClefX             = clefX,
            KeySignatureX     = clefX + clefW * sp,
            TimeSignatureX    = clefX + (clefW + keyW) * sp,
            CancelledFifths   = c.KeyChanged ? c.CancelledFifths : 0,
            Columns           = columns,
            StartBarline      = measure?.StartBarline ?? BarlineType.Single,
            // Back to back, the end and start signs share one thick bar.
            StartBarlineX     = headerWidth > 0 ? notesX : followsRepeat ? x - Engraving.ThickBar * sp : x,
            Ending            = ending,
            EndBarline        = measure?.EndBarline   ?? BarlineType.Single,
            ShowClef          = clefW > 0,
            ShowTimeSignature = timeW > 0,
            ShowKeySignature  = keyW > 0,
            TimeSignature     = c.Time,
            KeySignature      = c.Key,
            ClefType          = c.Clef.Type,
            Elements          = elements,
            Beams             = beams,
            Tuplets           = tuplets,
            Slurs             = curves,
            Dynamics          = (measure?.Dynamics ?? []).Select(d => new RenderedDynamic
                { Symbol = d.Symbol, X = XAt(d.TickOffset) - NoteHeadRx * sp, Y = below }).ToList(),
            Hairpins          = (measure?.Hairpins ?? []).Select(h => new RenderedHairpin
                { StartX = XAt(h.StartTick), EndX = XAt(h.EndTick), Y = below + sp, Type = h.Type }).ToList(),
            TempoMarkings     = (measure?.TempoMarkings ?? []).Select(t => new RenderedTempo
                { Text = t.Text, BPM = t.BPM, X = x + HeaderPadding * sp, Y = y - sp * 3.4 }).ToList()
        };
    }

    private static RenderedNoteElement BuildElement(Note note, Clef clef, double x, double y, double sp, VoicePlace? place)
    {
        x += (place?.Head ?? 0) * (note.Voice > 1 ? sp : 0);
        // Derived from pitch and clef, so files opened without an editor also draw correctly.
        int pos = note.Pitch is { } pitch ? PitchToStaffPosition(pitch, clef) : note.IsRest ? place?.RestPosition ?? 5 : note.StaffPosition;
        var chord = note.ChordNotes.Select(p => PitchToStaffPosition(p, clef)).ToList();
        int high = chord.Append(pos).Max(), low = chord.Append(pos).Min();
        double Y(int p) => y + (9 - p) * sp / 2.0;

        bool hasStem = !note.IsRest && note.Duration.Value < NoteValue.Whole;
        var stem = !hasStem ? StemDirection.None
            : place is not null ? (note.Voice == 1 ? StemDirection.Up : StemDirection.Down)
            : note.Stem is StemDirection.Up or StemDirection.Down && (note.BeamGroup > 0 || chord.Count == 0) ? note.Stem
            : high + low >= 10 ? StemDirection.Down : StemDirection.Up;
        bool up = stem == StemDirection.Up;
        double rx = NoteHeadRx * sp;

        // Neighbouring steps cannot share a column: push every second one to the other side.
        var inColumn = new HashSet<int> { pos };
        var chordX = new List<double>();
        foreach (int p in chord)
        {
            bool clash = inColumn.Contains(p - 1) || inColumn.Contains(p + 1);
            if (!clash) inColumn.Add(p);
            chordX.Add(clash ? x + (stem == StemDirection.Down ? -2 : 2) * rx : x);
        }

        int ledgers = RenderedNoteElement.LedgerPositions(pos).Count();
        return new RenderedNoteElement
        {
            NoteId           = note.Id,
            X = x, Y = Y(pos),
            StaffPosition    = pos,
            TickOffset       = note.TickOffset,
            DurationTicks    = note.Duration.Ticks,
            IsRest           = note.IsRest,
            InTuplet         = note.TupletGroup is not null,
            Voice            = note.Voice,
            SharesStaff      = place is not null,
            AccidentalShift  = place is null || note.Voice == 1 ? 0 : (place.Head + place.Accidental) * sp,
            DotShift         = place is null || note.Voice > 1 ? 0 : place.Head * sp,
            NeedsLedgerLines = ledgers > 0 && !note.IsRest,
            LedgerLineCount  = ledgers,
            LedgerLinesAbove = pos > 9,
            NoteValue        = note.Duration.Value,
            Dots             = note.Duration.Dots,
            Stem             = stem,
            StemX            = up ? x + rx : x - rx,
            StemStartY       = up ? Y(low) : Y(high),
            StemEndY         = !hasStem ? Y(pos) : up ? Y(high) - StemLength * sp : Y(low) + StemLength * sp,
            BeamGroup        = note.BeamGroup,
            IsBeamStart      = note.IsBeamStart,
            IsBeamEnd        = note.IsBeamEnd,
            ShowAccidental   = note.ShowAccidental,
            Accidental       = note.Pitch?.Accidental ?? Accidental.Natural,
            Articulation     = note.Articulation,
            Hand             = note.Hand,
            Lyrics           = note.Lyrics.Select(l => (l.Verse, l.Text, l.Syllable)).ToList(),
            ChordPositions   = note.ChordNotes.Select((p, i) =>
                (chord[i], note.ChordShowAccidentals.ElementAtOrDefault(i), p.Accidental)).ToList(),
            ChordX           = chordX
        };
    }

    // ── Beams ─────────────────────────────────────────────────────────

    /// <summary>One straight beam per group; stems are lengthened or shortened to meet it.</summary>
    private static List<RenderedBeam> BuildBeams(List<RenderedNoteElement> elements, double sp)
    {
        var beams = new List<RenderedBeam>();
        foreach (var grouping in elements.Where(e => e.BeamGroup > 0).GroupBy(e => e.BeamGroup))
        {
            var group = grouping.ToList();
            if (group.Count < 2) continue;
            var (first, last) = (group[0], group[^1]);
            double toHead = first.Stem == StemDirection.Up ? 1 : -1; // direction from beam to notehead

            double rise = Math.Clamp(last.StemEndY - first.StemEndY, -MaxBeamSlope * sp, MaxBeamSlope * sp);
            double slope = rise / Math.Max(1, last.StemX - first.StemX);
            double Line(RenderedNoteElement e) => first.StemEndY + slope * (e.StemX - first.StemX);

            // Move the whole beam away from the notes until the shortest stem is long enough.
            int levels = group.Max(BeamCount);
            double needed = (MinBeamedStem + (levels - 1) * BeamSpacing) * sp;
            double shift = group.Max(e => needed - (HeadNearBeam(e, sp) - Line(e)) * toHead);
            double offset = shift > 0 ? -shift * toHead : 0;
            foreach (var e in group) e.StemEndY = Line(e) + offset;

            for (int level = 0; level < levels; level++)
            {
                double dy = toHead * (level * BeamSpacing + BeamThickness / 2) * sp;
                void Add(double x1, double x2) => beams.Add(new RenderedBeam
                {
                    StartX = x1, StartY = first.StemEndY + slope * (x1 - first.StemX) + dy,
                    EndX   = x2, EndY   = first.StemEndY + slope * (x2 - first.StemX) + dy,
                    BeamLevel = level, Thickness = BeamThickness * sp
                });

                // Join each run of notes short enough for this level; a lone one gets a stub.
                for (int i = 0; i < group.Count; i++)
                {
                    if (BeamCount(group[i]) <= level) continue;
                    int end = i;
                    while (end + 1 < group.Count && BeamCount(group[end + 1]) > level) end++;
                    if (end > i) Add(group[i].StemX, group[end].StemX);
                    else if (i > 0) Add(group[i].StemX - sp, group[i].StemX);
                    else Add(group[i].StemX, group[i].StemX + sp);
                    i = end;
                }
            }
        }
        return beams;
    }

    /// <summary>Places each tuplet's number on the side its stems point to, outside the staff.</summary>
    private static List<RenderedTuplet> BuildTuplets(List<Note> notes, List<RenderedNoteElement> elements, double top, double sp)
    {
        var tuplets = new List<RenderedTuplet>();
        foreach (var group in notes.Zip(elements).Where(p => p.First.TupletGroup is not null).GroupBy(p => p.First.TupletGroup))
        {
            var members = group.Select(p => p.Second).ToList();
            var sounding = members.Where(e => !e.IsRest).ToList();
            bool above = members[0].SharesStaff ? members[0].Voice == 1 : sounding.Count(e => e.Stem != StemDirection.Down) * 2 >= sounding.Count;
            // One beam over all of them already shows what belongs together.
            bool beamed = members[0].BeamGroup > 0 && members.All(e => !e.IsRest && e.BeamGroup == members[0].BeamGroup);

            double Edge(RenderedNoteElement e)
            {
                var positions = e.ChordPositions.Select(c => c.StaffPosition).Append(e.StaffPosition);
                double head = top + (9 - (above ? positions.Max() : positions.Min())) * sp / 2 + (above ? -sp / 2 : sp / 2);
                bool mark = e.Articulation != Articulation.None && e.Stem == (above ? StemDirection.Down : StemDirection.Up);
                if (mark) head += (above ? -1 : 1) * TupletMarkRoom * sp;
                return above ? Math.Min(head, e.StemEndY) : Math.Max(head, e.StemEndY);
            }
            double y = above
                ? sounding.Select(Edge).Append(top).Min() - TupletGap * sp
                : sounding.Select(Edge).Append(top + StaffHeight * sp).Max() + TupletGap * sp;
            tuplets.Add(new RenderedTuplet(group.First().First.Duration.Tuplet.Actual,
                members[0].X - NoteHeadRx * sp, members[^1].X + NoteHeadRx * sp, y, above, HasBracket: !beamed));
        }
        return tuplets;
    }

    /// <summary>Y of the chord notehead closest to the beam.</summary>
    private static double HeadNearBeam(RenderedNoteElement e, double sp)
    {
        var positions = e.ChordPositions.Select(c => c.StaffPosition).Append(e.StaffPosition);
        int nearest = e.Stem == StemDirection.Up ? positions.Max() : positions.Min();
        return e.Y - (nearest - e.StaffPosition) * sp / 2.0;
    }

    private static int BeamCount(RenderedNoteElement e) => e.NoteValue switch
    {
        NoteValue.Eighth => 1, NoteValue.Sixteenth => 2, NoteValue.ThirtySecond => 3, NoteValue.SixtyFourth => 4, _ => 0
    };

    // ── Slurs and ties ────────────────────────────────────────────────

    /// <summary>Draws curves within one system. A curve leaving or entering the system is
    /// drawn up to its edge, so slurs and ties survive line breaks.</summary>
    private static void AddSlursAndTies(Staff staff, List<RenderedMeasure> measures,
        List<List<RenderedSlur>> output, double sp)
    {
        var here = measures.SelectMany((m, i) => m.Elements.Select(e => (Element: e, Index: i)))
            .ToDictionary(t => t.Element.NoteId);
        var order = staff.Measures.OrderBy(m => m.Number)
            .SelectMany(m => m.Notes).OrderBy(n => n.Voice).ToList(); // each voice from beginning to end
        var known = order.Select(n => n.Id).ToHashSet();

        void Curve(Guid from, Guid to, CurveDirection direction, bool tie, int positionOffset = 0)
        {
            bool hasStart = here.TryGetValue(from, out var start), hasEnd = here.TryGetValue(to, out var end);
            if (!hasStart && !hasEnd) return;
            var anchor = hasStart ? start.Element : end.Element;
            // By convention the curve goes on the notehead side, opposite the stem.
            bool up = direction == CurveDirection.Up ||
                      (direction == CurveDirection.Auto && (anchor.SharesStaff ? anchor.Voice == 1 : anchor.Stem != StemDirection.Up));
            // With two voices a slur goes on the stem side, from the ends of the stems.
            double Base(RenderedNoteElement e) => !tie && e.SharesStaff && e.Stem == (up ? StemDirection.Up : StemDirection.Down) ? e.StemEndY : e.Y;
            double side = up ? -1 : 1;
            double gap = side * sp * (tie ? 0.5 : 0.9) - positionOffset * sp / 2;
            double inset = tie ? NoteHeadRx * sp : 0;
            double x1 = hasStart ? start.Element.X + inset : measures[0].NotesStartX;
            double x2 = hasEnd ? end.Element.X - inset : measures[^1].NotesEndX;
            double y1 = Base(hasStart ? start.Element : end.Element) + gap;
            double y2 = Base(hasEnd ? end.Element : start.Element) + gap;
            double height = side * Math.Min(sp * (tie ? 0.9 : 2.2), sp * 0.5 + (x2 - x1) * 0.12);
            output[hasStart ? start.Index : 0].Add(new RenderedSlur
            {
                StartX = x1, StartY = y1, EndX = x2, EndY = y2,
                Cp1X = x1 + (x2 - x1) * 0.25, Cp1Y = y1 + height,
                Cp2X = x1 + (x2 - x1) * 0.75, Cp2Y = y2 + height,
                CurvesUp = up, IsTie = tie
            });
        }

        foreach (var slur in staff.Measures.SelectMany(m => m.Slurs))
            if (slur.StartNoteId != slur.EndNoteId && known.Contains(slur.StartNoteId) && known.Contains(slur.EndNoteId))
                Curve(slur.StartNoteId, slur.EndNoteId, slur.Direction, tie: false);

        for (int i = 0; i + 1 < order.Count; i++)
        {
            var (a, b) = (order[i], order[i + 1]);
            if (a.Voice != b.Voice || !a.IsTiedTo || a.Pitch is not { } pa || b.Pitch is not { } pb || pa.MidiNumber != pb.MidiNumber) continue;
            Curve(a.Id, b.Id, CurveDirection.Auto, tie: true);
            foreach (var p in a.ChordNotes.Where(b.ChordNotes.Contains))
            {
                int steps = 7 * (p.Octave - pa.Octave) + (int)p.Name - (int)pa.Name;
                Curve(a.Id, b.Id, steps > 0 ? CurveDirection.Up : CurveDirection.Down, tie: true, steps);
            }
        }
    }

    /// <summary>Staff position (1 = bottom line, 9 = top line) of a written pitch.</summary>
    private static int PitchToStaffPosition(Pitch pitch, Clef clef)
    {
        var bottom = Pitch.FromMidi(clef.BottomLineMidi);
        return 1 + 7 * (pitch.Octave - bottom.Octave) + (int)pitch.Name - (int)bottom.Name;
    }
}
