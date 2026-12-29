// File: ScoreCanvas.cs
// Description: The Avalonia control that paints a LayoutResult directly via DrawingContext — noteheads, stems, beams, staff lines, dynamics, slurs, lyrics, hand coloring, and note selection.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 3.3.0

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Rendering;

public sealed class NoteClickedEventArgs(Guid noteId, int measureNumber, Guid staffId, bool extend = false) : EventArgs
{
    public Guid NoteId { get; } = noteId;
    public int MeasureNumber { get; } = measureNumber;
    public Guid StaffId { get; } = staffId;
    /// <summary>Shift was held: extend the selection up to here.</summary>
    public bool Extend { get; } = extend;
}

public sealed class StaffPositionClickedEventArgs(
    Guid staffId, int measureNumber, int staffPosition,
    Clef clef, KeySignature keySignature, int insertIndex = int.MaxValue, Guid? chordNoteId = null,
    bool extend = false, int? beat = null) : EventArgs
{
    public Guid StaffId { get; } = staffId;
    public int MeasureNumber { get; } = measureNumber;
    public int StaffPosition { get; } = staffPosition;
    public Clef Clef { get; } = clef;
    public KeySignature KeySignature { get; } = keySignature;
    /// <summary>How many notes of the entry voice lie left of the click — where a new note belongs.</summary>
    public int InsertIndex { get; } = insertIndex;
    /// <summary>Set when the click is straight above or below a note of the entry voice: add to its chord.</summary>
    public Guid? ChordNoteId { get; } = chordNoteId;
    /// <summary>Tick in the measure, when the click is straight above or below a note of the other voice.</summary>
    public int? Beat { get; } = beat;
    /// <summary>Shift was held: extend the selection up to here instead of writing a note.</summary>
    public bool Extend { get; } = extend;
}

/// <summary>
/// Score canvas rendering all notation elements from a <see cref="LayoutResult"/>:
/// noteheads, stems, beams, flags, accidentals, rests, clefs,
/// time/key signatures, dynamics, hairpins, slurs, articulations,
/// tempo markings, lyrics, hand coloring, and note selection.
/// </summary>
public sealed class ScoreCanvas : Control
{
    // ── Styled properties ─────────────────────────────────────────────

    public static readonly StyledProperty<LayoutResult?> LayoutResultProperty =
        AvaloniaProperty.Register<ScoreCanvas, LayoutResult?>(nameof(LayoutResult));
    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<ScoreCanvas, double>(nameof(Zoom), 1.0);
    public static readonly StyledProperty<Guid?> SelectedNoteIdProperty =
        AvaloniaProperty.Register<ScoreCanvas, Guid?>(nameof(SelectedNoteId));
    public static readonly StyledProperty<bool> ShowHandColoringProperty =
        AvaloniaProperty.Register<ScoreCanvas, bool>(nameof(ShowHandColoring));
    public static readonly StyledProperty<double> PlaybackTickProperty =
        AvaloniaProperty.Register<ScoreCanvas, double>(nameof(PlaybackTick), -1.0);

    /// <summary>The measure and staff where typed or played notes go; tinted. 0 = none.</summary>
    public static readonly StyledProperty<int> CurrentMeasureProperty =
        AvaloniaProperty.Register<ScoreCanvas, int>(nameof(CurrentMeasure));
    public static readonly StyledProperty<Guid> CurrentStaffIdProperty =
        AvaloniaProperty.Register<ScoreCanvas, Guid>(nameof(CurrentStaffId));
    public int CurrentMeasure { get => GetValue(CurrentMeasureProperty); set => SetValue(CurrentMeasureProperty, value); }
    public Guid CurrentStaffId { get => GetValue(CurrentStaffIdProperty); set => SetValue(CurrentStaffIdProperty, value); }

    /// <summary>Shows a ghost note under the mouse, i.e. where a click would place one.</summary>
    public static readonly StyledProperty<bool> IsEntryModeProperty =
        AvaloniaProperty.Register<ScoreCanvas, bool>(nameof(IsEntryMode));
    /// <summary>Draws the drop shadow and border around each sheet (off when exporting).</summary>
    public static readonly StyledProperty<bool> ShowPageChromeProperty =
        AvaloniaProperty.Register<ScoreCanvas, bool>(nameof(ShowPageChrome), true);

    public bool IsEntryMode { get => GetValue(IsEntryModeProperty); set => SetValue(IsEntryModeProperty, value); }
    public bool ShowPageChrome { get => GetValue(ShowPageChromeProperty); set => SetValue(ShowPageChromeProperty, value); }
    public LayoutResult? LayoutResult { get => GetValue(LayoutResultProperty); set => SetValue(LayoutResultProperty, value); }
    public double Zoom { get => GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    /// <summary>Everything selected; <see cref="SelectedNoteId"/> is the end that moves.</summary>
    public static readonly StyledProperty<IReadOnlySet<Guid>?> SelectedNoteIdsProperty =
        AvaloniaProperty.Register<ScoreCanvas, IReadOnlySet<Guid>?>(nameof(SelectedNoteIds));
    public IReadOnlySet<Guid>? SelectedNoteIds { get => GetValue(SelectedNoteIdsProperty); set => SetValue(SelectedNoteIdsProperty, value); }

    private bool IsSelected(Guid noteId) => noteId == SelectedNoteId || SelectedNoteIds?.Contains(noteId) == true;

    public Guid? SelectedNoteId { get => GetValue(SelectedNoteIdProperty); set => SetValue(SelectedNoteIdProperty, value); }
    public bool ShowHandColoring { get => GetValue(ShowHandColoringProperty); set => SetValue(ShowHandColoringProperty, value); }
    /// <summary>Absolute domain tick of the playback cursor; &lt; 0 hides it.</summary>
    public double PlaybackTick { get => GetValue(PlaybackTickProperty); set => SetValue(PlaybackTickProperty, value); }

    /// <summary>Measures shaded because they are being looped.</summary>
    public static readonly StyledProperty<LoopRange?> LoopProperty = AvaloniaProperty.Register<ScoreCanvas, LoopRange?>(nameof(Loop));
    public LoopRange? Loop { get => GetValue(LoopProperty); set => SetValue(LoopProperty, value); }

    /// <summary>The voice new notes go into.</summary>
    public static readonly StyledProperty<int> EntryVoiceProperty = AvaloniaProperty.Register<ScoreCanvas, int>(nameof(EntryVoice), 1);
    public int EntryVoice { get => GetValue(EntryVoiceProperty); set => SetValue(EntryVoiceProperty, value); }

    // ── Events ────────────────────────────────────────────────────────

    public event EventHandler<NoteClickedEventArgs>? NoteClicked;
    public event EventHandler<StaffPositionClickedEventArgs>? StaffPositionClicked;
    /// <summary>Raised as the playback cursor moves; payload is its vertical centre (canvas Y) for auto-scroll.</summary>
    public event EventHandler<double>? PlaybackCursorMoved;

    // ── Brushes & pens ────────────────────────────────────────────────

    // White "paper" with black ink — classic engraving look (Encore-style),
    // deliberately independent of the dark application chrome so the score is
    // always legible. (The page used to be dark grey on a dark editor background,
    // which made the whole sheet invisible.)
    private static readonly IBrush InkBrush        = new SolidColorBrush(Color.FromRgb(20, 20, 20));
    private static readonly IBrush PageBrush       = new SolidColorBrush(Color.FromRgb(252, 251, 248));
    private static readonly IBrush PageShadowBrush = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0));
    private static readonly IBrush NoteBrush       = InkBrush;
    private static readonly IBrush RestBrush       = new SolidColorBrush(Color.FromRgb(30, 30, 30));
    private static readonly IBrush SelectBrush     = new SolidColorBrush(Color.FromArgb(210, 30, 110, 215));
    /// <summary>Colours of the two hands, on the sheet and on the piano keys.</summary>
    public static readonly IBrush RightHandBrush  = new SolidColorBrush(Color.FromRgb(40, 90, 200));
    public static readonly IBrush LeftHandBrush   = new SolidColorBrush(Color.FromRgb(190, 50, 50));
    private static readonly IBrush DynBrush        = InkBrush;
    private static readonly IBrush TempoBrush      = InkBrush;
    private static readonly IBrush MeasureNumBrush = new SolidColorBrush(Color.FromRgb(120, 120, 120));
    private static readonly IBrush LyricBrush      = new SolidColorBrush(Color.FromRgb(30, 30, 30));
    private static readonly IBrush AccBrush        = InkBrush;
    private static readonly IBrush ClefBrush       = InkBrush;

    private static readonly Pen StaffPen      = new(new SolidColorBrush(Color.FromRgb(40, 40, 40)), 1.0);
    private static readonly Pen BarlinePen    = new(new SolidColorBrush(Color.FromRgb(30, 30, 30)), 1.5);
    private static readonly Pen FinalBarPen   = new(new SolidColorBrush(Color.FromRgb(20, 20, 20)), 4.0);
    private static readonly Pen LedgerPen     = new(new SolidColorBrush(Color.FromRgb(40, 40, 40)), 1.0);
    private static readonly Pen StemPen       = new(new SolidColorBrush(Color.FromRgb(25, 25, 25)), 1.4);
    private static readonly Pen NoteOutline   = new(new SolidColorBrush(Color.FromRgb(20, 20, 20)), 1.2);
    private static readonly Pen HairpinPen    = new(new SolidColorBrush(Color.FromRgb(30, 30, 30)), 1.5);
    private static readonly Pen SlurPen       = new(new SolidColorBrush(Color.FromRgb(30, 30, 30)), 1.5);
    private static readonly Pen RepeatBarPen  = new(new SolidColorBrush(Color.FromRgb(30, 30, 30)), 3.0);
    private static readonly Pen PageBorderPen = new(new SolidColorBrush(Color.FromRgb(205, 205, 205)), 1.0);

    // Playback cursor (accent blue, matches the app's #007ACC accent).
    private static readonly Pen    CursorPen        = new(new SolidColorBrush(Color.FromArgb(225, 0, 122, 204)), 2.0);
    private static readonly IBrush CursorBandBrush  = new SolidColorBrush(Color.FromArgb(36, 0, 122, 204));
    private static readonly IBrush PlayingNoteBrush = new SolidColorBrush(Color.FromRgb(0, 122, 204));

    private static readonly IBrush SelectionHalo    = new SolidColorBrush(Color.FromArgb(70, 30, 110, 215));
    private static readonly IBrush CurrentMeasureBrush = new SolidColorBrush(Color.FromArgb(28, 0, 122, 204));
    private static readonly IBrush LoopBandBrush    = new SolidColorBrush(Color.FromArgb(46, 240, 170, 20));
    private static readonly Pen    LoopEdgePen      = new(new SolidColorBrush(Color.FromRgb(214, 140, 0)), 2.5);
    private static readonly IBrush GhostBrush       = new SolidColorBrush(Color.FromArgb(110, 0, 122, 204));

    private static readonly Typeface MusicTypeface  = new(FontFamily.Default, FontStyle.Normal, FontWeight.Normal);
    private static readonly Typeface BoldTypeface   = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
    private static readonly Typeface ItalicTypeface = new(FontFamily.Default, FontStyle.Italic, FontWeight.Normal);

    // ── Constructor ───────────────────────────────────────────────────

    public ScoreCanvas()
    {
        // Layout/zoom changes alter the control's desired size, so they must
        // invalidate *measure* (to update the ScrollViewer extent) as well as
        // the visual. Without InvalidateMeasure the scroll area never resizes
        // when zooming or adding measures.
        LayoutResultProperty.Changed.AddClassHandler<ScoreCanvas>((s, _) => { s.InvalidateMeasure(); s.InvalidateVisual(); });
        ZoomProperty.Changed.AddClassHandler<ScoreCanvas>((s, _) => { s.InvalidateMeasure(); s.InvalidateVisual(); });
        SelectedNoteIdProperty.Changed.AddClassHandler<ScoreCanvas>((s, _) => s.InvalidateVisual());
        SelectedNoteIdsProperty.Changed.AddClassHandler<ScoreCanvas>((s, _) => s.InvalidateVisual());
        ShowHandColoringProperty.Changed.AddClassHandler<ScoreCanvas>((s, _) => s.InvalidateVisual());
        PlaybackTickProperty.Changed.AddClassHandler<ScoreCanvas>((s, _) => s.OnPlaybackTickChanged());
        CurrentMeasureProperty.Changed.AddClassHandler<ScoreCanvas>((s, _) => s.InvalidateVisual());
        CurrentStaffIdProperty.Changed.AddClassHandler<ScoreCanvas>((s, _) => s.InvalidateVisual());
        LoopProperty.Changed.AddClassHandler<ScoreCanvas>((s, _) => s.InvalidateVisual());
        IsEntryModeProperty.Changed.AddClassHandler<ScoreCanvas>((s, _) => s.InvalidateVisual());
        Focusable = true; // clicking the sheet takes focus back from toolbar buttons
        this.AddHandler(PointerPressedEvent, OnPointerPressed);
        this.AddHandler(PointerMovedEvent, OnPointerMoved);
        this.AddHandler(PointerExitedEvent, (_, _) => { _hover = null; InvalidateVisual(); });
    }

    // ── Size ─────────────────────────────────────────────────────────

    protected override Size MeasureOverride(Size availableSize)
    {
        var layout = LayoutResult;
        if (layout is null || layout.Pages.Count == 0) return base.MeasureOverride(availableSize);
        double w = layout.Pages.Max(p => p.WidthPx);
        double h = layout.Pages.Sum(p => p.HeightPx);
        return new Size(w, h);
    }

    // ── Render ────────────────────────────────────────────────────────

    public override void Render(DrawingContext ctx)
    {
        var layout = LayoutResult;
        if (layout is null) return;
        // Pages are laid out in their own coordinates; stack them down the canvas.
        double offset = 0;
        foreach (var page in layout.Pages)
        {
            using (ctx.PushTransform(Matrix.CreateTranslation(0, offset)))
                DrawPage(ctx, page);
            offset += page.HeightPx;
        }

        DrawPlaybackCursor(ctx);
        DrawGhostNote(ctx);
    }

    // ── Playback cursor ──────────────────────────────────────────────

    /// <summary>Where the playback cursor is: its system, measure column and page offset.</summary>
    private readonly record struct CursorSpot(RenderedSystem System, int MeasureIndex, double PageY, double Tick);

    /// <summary>Walks the measures, using each one's meter, to find the current tick —
    /// the same way the MIDI converter advances time.</summary>
    private CursorSpot? FindCursor()
    {
        if (PlaybackTick < 0 || LayoutResult is not { } layout) return null;
        double start = 0, pageY = 0;
        foreach (var page in layout.Pages)
        {
            foreach (var system in page.Systems.Where(s => s.Staves.Count > 0))
            {
                var measures = system.Staves[0].Measures;
                for (int i = 0; i < measures.Count; i++)
                {
                    int length = Math.Max(1, measures[i].TimeSignature.TicksPerMeasure);
                    if (PlaybackTick < start + length)
                        return new CursorSpot(system, i, pageY, PlaybackTick - start);
                    start += length;
                }
            }
            pageY += page.HeightPx;
        }
        return null;
    }

    /// <summary>Repaints and reports the new position. Done here rather than while painting:
    /// scrolling from inside Render is illegal in Avalonia and crashed the app.</summary>
    private void OnPlaybackTickChanged()
    {
        InvalidateVisual();
        if (FindCursor() is { } spot)
            PlaybackCursorMoved?.Invoke(this, spot.PageY + spot.System.Y + spot.System.Height / 2);
    }

    /// <summary>Draws a band over the active measure, a line at the current time, and a
    /// highlight on every note that is sounding.</summary>
    private void DrawPlaybackCursor(DrawingContext ctx)
    {
        if (FindCursor() is not { } spot) return;
        using var _ = ctx.PushTransform(Matrix.CreateTranslation(0, spot.PageY));

        var staves = spot.System.Staves;
        var measure = staves[0].Measures[spot.MeasureIndex];
        double sp = staves[0].Height / 4.0;
        double top = staves[0].Y - sp * 1.5;
        double bottom = staves[^1].Y + staves[^1].Height + sp * 1.5;
        double x = measure.XAtTick(spot.Tick);

        ctx.FillRectangle(CursorBandBrush, new Rect(measure.X, top, measure.Width, bottom - top));
        ctx.DrawLine(CursorPen, new Point(x, top), new Point(x, bottom));

        foreach (var staff in staves.Where(s => spot.MeasureIndex < s.Measures.Count))
        foreach (var el in staff.Measures[spot.MeasureIndex].Elements)
        {
            if (el.IsRest || spot.Tick < el.TickOffset || spot.Tick >= el.TickOffset + el.DurationTicks) continue;
            ctx.DrawEllipse(PlayingNoteBrush, null, new Point(el.X, el.Y), HeadRx(sp), HeadRy(sp));
            for (int i = 0; i < el.ChordPositions.Count; i++)
                ctx.DrawEllipse(PlayingNoteBrush, null,
                    new Point(el.ChordX[i], staff.Y + NoteYFromPos(el.ChordPositions[i].StaffPosition, sp)), HeadRx(sp), HeadRy(sp));
        }
    }

    // ── Entry preview ────────────────────────────────────────────────

    private Hit? _hover;

    /// <summary>Previews the note a click would place, including its ledger lines.</summary>
    private void DrawGhostNote(DrawingContext ctx)
    {
        if (!IsEntryMode || _hover is not { Element: null } hit) return;
        double sp = hit.Staff.Height / 4.0;
        double y = hit.PageY + hit.Staff.Y + NoteYFromPos(hit.StaffPosition, sp);
        foreach (int p in RenderedNoteElement.LedgerPositions(hit.StaffPosition))
        {
            double ly = hit.PageY + hit.Staff.Y + NoteYFromPos(p, sp);
            ctx.DrawLine(LedgerPen, new Point(hit.X - sp, ly), new Point(hit.X + sp, ly));
        }
        ctx.DrawEllipse(GhostBrush, null, new Point(hit.X, y), HeadRx(sp), HeadRy(sp));
    }

    private void DrawPage(DrawingContext ctx, RenderedPage page)
    {
        // Drop shadow, then the white paper with a crisp border, so the sheet
        // reads as a physical page sitting on the (dark) editor workspace.
        double pad = ShowPageChrome ? 12 : 0;
        var pageRect = new Rect(pad, pad,
            Math.Max(0, page.WidthPx - pad * 2),
            Math.Max(0, page.HeightPx - pad * 2));
        if (ShowPageChrome)
            ctx.FillRectangle(PageShadowBrush,
                new Rect(pageRect.X + 4, pageRect.Y + 4, pageRect.Width, pageRect.Height));
        ctx.FillRectangle(PageBrush, pageRect);
        if (ShowPageChrome) ctx.DrawRectangle(null, PageBorderPen, pageRect);

        DrawTitleBlock(ctx, page);
        foreach (var system in page.Systems)
            DrawSystem(ctx, system);
    }

    private static void DrawTitleBlock(DrawingContext ctx, RenderedPage page)
    {
        double sp = page.StaffSpace;
        if (sp <= 0) return;
        void Line(string text, Typeface face, double size, double y, bool right)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var ft = Text(text, face, size * sp, InkBrush);
            double margin = page.Systems.Count > 0 ? page.Systems[0].X : 0;
            ctx.DrawText(ft, new Point(right ? page.WidthPx - margin - ft.Width : (page.WidthPx - ft.Width) / 2, page.TitleY + y * sp));
        }
        Line(page.Title, BoldTypeface, 2.4, 0, right: false);
        Line(page.Subtitle, MusicTypeface, 1.4, 3.1, right: false);
        Line(page.Composer, ItalicTypeface, 1.3, 4.0, right: true);
    }

    private static FormattedText Text(string text, Typeface face, double size, IBrush brush) =>
        new(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush);

    /// <summary>Shades the looped measures, with a line where the loop begins and ends.</summary>
    private void DrawLoop(DrawingContext ctx, RenderedSystem system)
    {
        if (Loop is not { } loop || system.Staves.Count == 0) return;
        var inside = system.Staves[0].Measures.Where(m => m.MeasureNumber >= loop.First && m.MeasureNumber <= loop.Last).ToList();
        if (inside.Count == 0) return;
        double reach = system.Staves[0].Height / 4.0 * 1.5; // as far as the playback band
        double top = system.Staves[0].Y - reach, bottom = system.Staves[^1].Y + system.Staves[^1].Height + reach;
        double left = inside[0].X, right = inside[^1].X + inside[^1].Width;
        ctx.FillRectangle(LoopBandBrush, new Rect(left, top, right - left, bottom - top));
        if (inside[0].MeasureNumber == loop.First) ctx.DrawLine(LoopEdgePen, new Point(left, top), new Point(left, bottom));
        if (inside[^1].MeasureNumber == loop.Last) ctx.DrawLine(LoopEdgePen, new Point(right, top), new Point(right, bottom));
    }

    private void DrawSystem(DrawingContext ctx, RenderedSystem system)
    {
        DrawLoop(ctx, system);
        // A line down the left edge ties the staves (e.g. both piano hands) together.
        if (system.Staves.Count > 1)
        {
            double space = system.Staves[0].Height / 4.0;
            DrawStroke(ctx, Engraving.SystemLine(system, space));
            foreach (var brace in Engraving.Braces(system, LelandGlyphs.Instance)) DrawSymbol(ctx, brace, space);
        }
        // Number each measure once, above the top staff.
        if (system.Staves.Count > 0)
            foreach (var m in system.Staves[0].Measures)
            {
                double sp = system.Staves[0].Height / 4.0;
                ctx.DrawText(Text(m.MeasureNumber.ToString(), MusicTypeface, sp, MeasureNumBrush),
                    new Point(m.X + 2, system.Staves[0].Y - sp * 1.9));
            }
        for (int i = 0; i < system.Staves.Count; i++)
        {
            var staff = system.Staves[i];
            // Bar lines run on to the next staff of the same instrument.
            DrawStaff(ctx, staff, staff.JoinsNext ? system.Staves[i + 1].Y : staff.Y + staff.Height);
        }
    }

    // ── Staff ─────────────────────────────────────────────────────────

    private void DrawStaff(DrawingContext ctx, RenderedStaff staff, double barBottom)
    {
        if (staff.Measures.Count == 0) return;
        double sp = staff.Height / 4.0;  // pixels per staff space

        double startX = staff.Measures[0].X;
        double endX   = staff.Measures[^1].X + staff.Measures[^1].Width;

        if (staff.StaffId == CurrentStaffId && staff.Measures.FirstOrDefault(m => m.MeasureNumber == CurrentMeasure) is { } current)
            ctx.FillRectangle(CurrentMeasureBrush, new Rect(current.X, staff.Y - sp, current.Width, staff.Height + 2 * sp));

        // 5 staff lines
        for (int line = 0; line < 5; line++)
        {
            double ly = staff.Y + line * sp;
            DrawStroke(ctx, new Stroke(startX, ly, endX, ly, Engraving.StaffLine(sp)));
        }

        foreach (var measure in staff.Measures)
            DrawMeasure(ctx, measure, staff, sp, barBottom);
    }

    // ── Measure ───────────────────────────────────────────────────────

    private void DrawMeasure(DrawingContext ctx, RenderedMeasure m, RenderedStaff staff, double sp, double barBottom)
    {
        double x = m.X;
        double y = staff.Y;
        double h = staff.Height;

        foreach (var stroke in Engraving.Strokes(m, y, sp, barBottom)) DrawStroke(ctx, stroke);
        foreach (var beam in m.Beams) DrawBeam(ctx, beam, sp);
        foreach (var symbol in Engraving.Symbols(m, y, sp, LelandGlyphs.Instance)) DrawSymbol(ctx, symbol, sp, m);
        foreach (var elem in m.Elements) DrawLyrics(ctx, elem, y + h, sp);
        foreach (var tempo in m.TempoMarkings) DrawTempo(ctx, tempo, sp);
        if (m.Ending is { IsFirst: true } ending)
            ctx.DrawText(Text(ending.Text, MusicTypeface, sp * EndingTextSize, NoteBrush),
                new Point(x + sp * 0.4, y - (Engraving.EndingHeight - 0.15) * sp));

        // Hairpins
        foreach (var hp in m.Hairpins)
            DrawHairpin(ctx, hp, sp);

        // Slurs
        foreach (var slur in m.Slurs)
            DrawSlur(ctx, slur, sp);
    }

    // ── Symbols and lines ─────────────────────────────────────────────

    private const double EndingTextSize = 1.3;

    /// <summary>Font outlines as drawable shapes, shared by all canvases.</summary>
    private static readonly Dictionary<MusicSymbol, Geometry> SymbolShapes = [];

    private static Geometry ShapeOf(MusicSymbol symbol)
    {
        if (!SymbolShapes.TryGetValue(symbol, out var shape))
            // F1: overlapping parts of an outline are filled, as in fonts and in SVG.
            SymbolShapes[symbol] = shape = Geometry.Parse("F1 " + LelandGlyphs.Instance.Outline(symbol));
        return shape;
    }

    private static void DrawStroke(DrawingContext ctx, Stroke s) =>
        ctx.DrawLine(new Pen(InkBrush, Math.Max(MinLineWidth, s.Width)), new Point(s.X1, s.Y1), new Point(s.X2, s.Y2));

    /// <summary>Thinner lines would fade away when zoomed out.</summary>
    private const double MinLineWidth = 0.8;

    private void DrawSymbol(DrawingContext ctx, PlacedSymbol symbol, double sp, RenderedMeasure? measure = null)
    {
        IBrush ink = InkBrush;
        if (symbol.NoteId is { } id)
        {
            if (IsSelected(id)) ink = SelectBrush;
            else if (ShowHandColoring && symbol.Role == SymbolRole.Notehead)
                ink = measure?.Elements.FirstOrDefault(e => e.NoteId == id)?.Hand switch
                {
                    Hand.Right => RightHandBrush, Hand.Left => LeftHandBrush, _ => InkBrush
                };
        }
        double scale = sp / IMusicGlyphs.UnitsPerSpace * symbol.Scale;
        using (ctx.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(symbol.X, symbol.Y)))
            ctx.DrawGeometry(ink, null, ShapeOf(symbol.Symbol));
    }

    private static void DrawLyrics(DrawingContext ctx, RenderedNoteElement elem, double staffBottom, double sp)
    {
        foreach (var (verse, text, syllable) in elem.Lyrics)
        {
            string lyricText = syllable switch
            {
                LyricSyllable.Begin  => text + "-",
                LyricSyllable.Middle => "-" + text + "-",
                LyricSyllable.End    => "-" + text,
                _                    => text
            };
            var ft = Text(lyricText, ItalicTypeface, sp, LyricBrush);
            ctx.DrawText(ft, new Point(elem.X - ft.Width / 2, staffBottom + sp * 0.6 + (verse - 1) * sp * 1.4));
        }
    }

    // ── Beam ─────────────────────────────────────────────────────────

    private static void DrawBeam(DrawingContext ctx, RenderedBeam beam, double sp)
    {
        double half = beam.Thickness / 2;
        var geo = new StreamGeometry();
        using (var gc = geo.Open())
        {
            gc.BeginFigure(new Point(beam.StartX, beam.StartY - half), true);
            gc.LineTo(new Point(beam.EndX, beam.EndY - half));
            gc.LineTo(new Point(beam.EndX, beam.EndY + half));
            gc.LineTo(new Point(beam.StartX, beam.StartY + half));
            gc.EndFigure(true);
        }
        ctx.DrawGeometry(NoteBrush, null, geo);
    }

    // ── Hairpin ──────────────────────────────────────────────────────

    private static void DrawHairpin(DrawingContext ctx, RenderedHairpin hp, double sp)
    {
        double openW = sp * 0.6;
        if (hp.Type == HairpinType.Crescendo)
        {
            ctx.DrawLine(HairpinPen, new Point(hp.StartX, hp.Y), new Point(hp.EndX, hp.Y - openW));
            ctx.DrawLine(HairpinPen, new Point(hp.StartX, hp.Y), new Point(hp.EndX, hp.Y + openW));
        }
        else
        {
            ctx.DrawLine(HairpinPen, new Point(hp.StartX, hp.Y - openW), new Point(hp.EndX, hp.Y));
            ctx.DrawLine(HairpinPen, new Point(hp.StartX, hp.Y + openW), new Point(hp.EndX, hp.Y));
        }
    }

    // ── Slur ─────────────────────────────────────────────────────────

    private static void DrawSlur(DrawingContext ctx, RenderedSlur slur, double sp)
    {
        var geo = new StreamGeometry();
        using (var gc = geo.Open())
        {
            gc.BeginFigure(new Point(slur.StartX, slur.StartY), false);
            gc.CubicBezierTo(
                new Point(slur.Cp1X, slur.Cp1Y),
                new Point(slur.Cp2X, slur.Cp2Y),
                new Point(slur.EndX, slur.EndY));
        }
        ctx.DrawGeometry(null, SlurPen, geo);
    }

    // ── Tempo ─────────────────────────────────────────────────────────

    private static void DrawTempo(DrawingContext ctx, RenderedTempo tempo, double sp)
    {
        string text = tempo.BPM.HasValue ? $"{tempo.Text}  ♩ = {tempo.BPM}" : tempo.Text;
        var ft = new FormattedText(text,
            System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, BoldTypeface, sp * 1.1, TempoBrush);
        ctx.DrawText(ft, new Point(tempo.X, tempo.Y));
    }

    // ── Input ─────────────────────────────────────────────────────────

    /// <summary>What lies under a point of the sheet. <c>Element</c> is set only when the
    /// point is on an existing notehead or rest.</summary>
    private sealed record Hit(RenderedStaff Staff, RenderedMeasure Measure, int StaffPosition, double X,
        double PageY, int InsertIndex, RenderedNoteElement? Element, Guid? ChordNoteId, int? Beat = null);

    // Reach of a staff above and below its lines: enough for four ledger lines.
    private const double StaffReach = 5.5;

    private Hit? HitTestScore(Point pos)
    {
        double pageY = 0;
        foreach (var page in LayoutResult?.Pages ?? [])
        {
            if (pos.Y < pageY + page.HeightPx) return HitTestPage(page, new Point(pos.X, pos.Y - pageY), pageY);
            pageY += page.HeightPx;
        }
        return null;
    }

    private Hit? HitTestPage(RenderedPage page, Point pos, double pageY)
    {
        // Existing notes win, even where the reach of two staves overlaps.
        var staves = page.Systems.SelectMany(s => s.Staves).Where(s => s.Measures.Count > 0).ToList();
        foreach (var staff in staves)
        {
            double sp = staff.Height / 4.0;
            foreach (var measure in staff.Measures)
            foreach (var el in measure.Elements)
                if (IsOnElement(el, staff, pos, sp))
                    return new Hit(staff, measure, el.StaffPosition, el.X, pageY, 0, el, null);
        }

        // Otherwise the nearest staff line-up claims the click.
        double Distance(RenderedStaff s) => Math.Max(0, Math.Max(s.Y - pos.Y, pos.Y - s.Y - s.Height));
        var nearest = staves.Where(s => pos.X >= s.Measures[0].X && pos.X < s.Measures[^1].X + s.Measures[^1].Width)
            .MinBy(Distance);
        if (nearest is null || Distance(nearest) > StaffReach * nearest.Height / 4.0) return null;

        double space = nearest.Height / 4.0;
        var hit = nearest.Measures.Last(m => pos.X >= m.X);
        int position = YToStaffPosition(pos.Y, nearest.Y, space);
        // Straight above or below a note means "same beat": build a chord, or fill a tuplet's rest.
        // Over a note of the other voice it means its beat.
        bool Here(RenderedNoteElement e) => Math.Abs(e.X - pos.X) < space * 0.75;
        var column = hit.Elements.FirstOrDefault(e => e.Voice == EntryVoice && (!e.IsRest || e.InTuplet) && Here(e));
        var other = column is null ? hit.Elements.FirstOrDefault(e => e.Voice != EntryVoice && Here(e)) : null;
        int index = hit.Elements.Count(e => e.Voice == EntryVoice && e.X < pos.X);
        double x = (column ?? other)?.X ?? Math.Max(pos.X, hit.NotesStartX + space);
        return new Hit(nearest, hit, position, x, pageY, index, null, column?.NoteId, other?.TickOffset);
    }

    private static bool IsOnElement(RenderedNoteElement el, RenderedStaff staff, Point pos, double sp)
    {
        if (el.IsRest) // taller than a notehead
            return Math.Abs(pos.X - el.X) < sp && Math.Abs(pos.Y - el.Y) < sp * 1.5;

        // Half a step vertically, so neighbouring lines and spaces stay clickable.
        bool On(double x, double y) => Math.Abs(pos.X - x) < sp * 0.75 && Math.Abs(pos.Y - y) < sp * 0.25;
        if (On(el.X, el.Y)) return true;
        for (int i = 0; i < el.ChordPositions.Count; i++)
            if (On(el.ChordX[i], staff.Y + NoteYFromPos(el.ChordPositions[i].StaffPosition, sp))) return true;
        return false;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!IsEntryMode && _hover is null) return;
        _hover = IsEntryMode ? HitTestScore(e.GetPosition(this)) : null;
        InvalidateVisual();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        if (HitTestScore(e.GetPosition(this)) is not { } hit) return;
        e.Handled = true;
        bool extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        // Selection itself belongs to the view model (SelectedNoteId is bound to it).
        if (hit.Element is { } element)
        {
            NoteClicked?.Invoke(this, new NoteClickedEventArgs(element.NoteId, hit.Measure.MeasureNumber, hit.Staff.StaffId, extend));
            return;
        }

        Clef clef = hit.Measure.ClefType switch
        {
            ClefType.Bass  => Clef.Bass,
            ClefType.Alto  => Clef.Alto,
            ClefType.Tenor => Clef.Tenor,
            _              => Clef.Treble
        };
        StaffPositionClicked?.Invoke(this, new StaffPositionClickedEventArgs(
            hit.Staff.StaffId, hit.Measure.MeasureNumber, hit.StaffPosition,
            clef, hit.Measure.KeySignature, hit.InsertIndex, hit.ChordNoteId, extend, hit.Beat));
    }

    /// <summary>Canvas rectangle around a note's staff column, for scrolling it into view.</summary>
    public Rect? GetNoteBounds(Guid noteId)
    {
        double pageY = 0;
        foreach (var page in LayoutResult?.Pages ?? [])
        {
            foreach (var staff in page.Systems.SelectMany(s => s.Staves))
            foreach (var el in staff.Measures.SelectMany(m => m.Elements))
                if (el.NoteId == noteId)
                {
                    double sp = staff.Height / 4.0;
                    return new Rect(el.X - sp * 3, pageY + Math.Min(staff.Y, el.Y) - sp * 4,
                        sp * 6, staff.Height + Math.Abs(el.Y - staff.Y) + sp * 8);
                }
            pageY += page.HeightPx;
        }
        return null;
    }

    /// <summary>Bounds of the whole line of music holding a measure, for scrolling to it.</summary>
    public Rect? GetLineBounds(int measureNumber)
    {
        double pageY = 0;
        foreach (var page in LayoutResult?.Pages ?? [])
        {
            if (page.Systems.FirstOrDefault(s => s.FirstMeasure <= measureNumber && measureNumber <= s.LastMeasure) is { } line)
                return new Rect(line.X, pageY + line.Y, line.Width, line.Height)
                    .Inflate(new Thickness(0, line.Staves[0].Height));
            pageY += page.HeightPx;
        }
        return null;
    }

    // ── Helpers ───────────────────────────────────────────────────────

    private static double HeadRx(double sp) => sp * 0.62;
    private static double HeadRy(double sp) => sp * 0.46;
    private static double NoteYFromPos(int pos, double sp) => (9 - pos) * (sp / 2.0);
    private static int YToStaffPosition(double y, double staffTop, double sp) =>
        9 - (int)Math.Round((y - staffTop) / (sp / 2.0));
}
