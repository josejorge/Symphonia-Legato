// File: SymbolIcon.cs
// Description: Draws the toolbar icons — notes, rests, musical marks and application commands — as vectors, so they look the same on every system.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.2.1

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace SymphoniaLegato.Desktop.Controls;

/// <summary>Every icon the application draws.</summary>
public enum Symbol
{
    // Notes and rests
    WholeNote, HalfNote, QuarterNote, EighthNote, SixteenthNote, ThirtySecondNote, DottedNote, Triplet, Rest,
    // Marks
    Sharp, Flat, Natural, Staccato, Accent, Tenuto, Fermata, Marcato, Tie, Slur, Crescendo, Diminuendo,
    // Score structure
    AddLine, AddMeasure, RemoveMeasure, RepeatStart, RepeatEnd, FirstEnding, SecondEnding,
    // Commands
    New, Open, Save, Undo, Redo, Cut, Copy, Paste, Rewind, Play, Pause, Stop, Loop, Metronome, CountIn, Plus, Minus,
    Piano, Mixer, History, Assistant, Theme, Pencil, Delete, Hands, Close, Refresh
}

/// <summary>
/// One icon, drawn in the inherited foreground colour. Fonts are avoided on purpose: few
/// systems have the musical characters, and emoji ignore the theme's colours.
/// </summary>
public sealed class SymbolIcon : Control
{
    /// <summary>All shapes are described on a square of this size and scaled to fit.</summary>
    private const double DesignSize = 24;
    private const double StrokeWidth = 1.7;
    private const double TextSize = 11;

    public static readonly StyledProperty<Symbol> SymbolProperty =
        AvaloniaProperty.Register<SymbolIcon, Symbol>(nameof(Symbol));

    public Symbol Symbol { get => GetValue(SymbolProperty); set => SetValue(SymbolProperty, value); }

    static SymbolIcon()
    {
        AffectsRender<SymbolIcon>(SymbolProperty, TextElement.ForegroundProperty);
        WidthProperty.OverrideDefaultValue<SymbolIcon>(DesignSize);
        HeightProperty.OverrideDefaultValue<SymbolIcon>(DesignSize);
    }

    /// <summary>Path data to outline, path data to fill, and text; any may be missing.</summary>
    private sealed record Shape(string? Stroke = null, string? Fill = null, string? Text = null);

    private static readonly Dictionary<Symbol, Shape> Shapes = new()
    {
        [Symbol.WholeNote]        = new(Head(12, 12, 1.3)),
        [Symbol.HalfNote]         = new(Head(10, 18) + Stem(10, 18)),
        [Symbol.QuarterNote]      = new(Stem(10, 18), Head(10, 18)),
        [Symbol.EighthNote]       = new(Stem(8, 18) + Flags(8, 1), Head(8, 18)),
        [Symbol.SixteenthNote]    = new(Stem(8, 18) + Flags(8, 2), Head(8, 18)),
        [Symbol.ThirtySecondNote] = new(Stem(8, 18) + Flags(8, 3), Head(8, 18)),
        [Symbol.DottedNote]       = new(Stem(8, 18), Head(8, 18) + Dot(17.5, 18)),
        [Symbol.Triplet]          = new("M3,18 V12 H7 M17,12 H21 V18", Text: "3"),
        [Symbol.Rest]             = new("M10,3.5 L14.5,9 C11,11.5 11.5,12.5 15.5,16.5 C11,14.8 9,17 13,21"),

        [Symbol.Sharp]      = new("M9,4 V21 M15,3 V20 M6,10 L18,7 M6,17 L18,14"),
        [Symbol.Flat]       = new("M9,3 V20 C13,17 17,14 15.5,11.5 C14,9.5 10.5,11 9,13"),
        [Symbol.Natural]    = new("M9,3 V17 L15,15 M15,21 V7 L9,9"),
        [Symbol.Staccato]   = new(null, Head(12, 9) + Dot(12, 18)),
        [Symbol.Accent]     = new("M5,7 L19,12 L5,17"),
        [Symbol.Tenuto]     = new("M6,18 H18", Head(12, 9)),
        [Symbol.Fermata]    = new("M4,17 C4,4 20,4 20,17", Dot(12, 15.5)),
        [Symbol.Marcato]    = new("M7,18 L12,6 L17,18"),
        [Symbol.Tie]        = new("M5,14 C8,20 16,20 19,14", Head(5, 9) + Head(19, 9)),
        [Symbol.Slur]       = new("M4,12 C6,4 15,2 19,7", Head(5, 18) + Head(19, 13)),
        [Symbol.Crescendo]  = new("M21,7 L3,12 L21,17"),
        [Symbol.Diminuendo] = new("M3,7 L21,12 L3,17"),

        [Symbol.AddLine]       = new("M3,4 H21 M3,8 H21 M3,12 H21 M3,17 H11 M17.5,14.5 V21.5 M14,18 H21"),
        [Symbol.AddMeasure]    = new("M3,6 H13 M3,10 H13 M3,14 H13 M3,18 H13 M3,6 V18 M13,6 V18 M19,8.5 V15.5 M15.5,12 H22.5"),
        [Symbol.RemoveMeasure] = new("M3,6 H13 M3,10 H13 M3,14 H13 M3,18 H13 M3,6 V18 M13,6 V18 M15.5,12 H22.5"),

        [Symbol.RepeatStart]   = new("M10.5,4 V20", "M4,4 H7.5 V20 H4 Z " + Dot(15.5, 9) + Dot(15.5, 15)),
        [Symbol.RepeatEnd]     = new("M13.5,4 V20", "M16.5,4 H20 V20 H16.5 Z " + Dot(8.5, 9) + Dot(8.5, 15)),
        [Symbol.FirstEnding]   = new("M3,20 V4 H21 V8", Text: "1."),
        [Symbol.SecondEnding]  = new("M3,20 V4 H21", Text: "2."),

        [Symbol.New]       = new("M6,3 H14 L19,8 V21 H6 Z M14,3 V8 H19"),
        [Symbol.Open]      = new("M3,19 V5 H9 L11,8 H19 V11 M3,19 L6.5,11 H22 L18.5,19 Z"),
        [Symbol.Save]      = new("M4,4 H17 L20,7 V20 H4 Z M8,4 V9 H15 V4 M7,20 V13 H17 V20"),
        [Symbol.Undo]      = new("M8,5 L4,9 L8,13 M4,9 H14 C21.5,9 21.5,19 14,19 H9"),
        [Symbol.Redo]      = new("M16,5 L20,9 L16,13 M20,9 H10 C2.5,9 2.5,19 10,19 H15"),
        [Symbol.Cut]       = new("M6,3 L16.5,16.5 M18,3 L7.5,16.5 " + Circle(6, 18.5, 2.5) + Circle(18, 18.5, 2.5)),
        [Symbol.Copy]      = new("M8,8 H20 V21 H8 Z M16,8 V3 H4 V16 H8"),
        [Symbol.Paste]     = new("M8,5 H5 V21 H19 V5 H16 M8,3 H16 V7 H8 Z M8.5,12 H15.5 M8.5,16 H15.5"),
        [Symbol.Rewind]    = new(null, "M20,5 L9,12 L20,19 Z M5,5 H8 V19 H5 Z"),
        [Symbol.Play]      = new(null, "M7,4 L20,12 L7,20 Z"),
        [Symbol.Pause]     = new(null, "M6,4 H10 V20 H6 Z M14,4 H18 V20 H14 Z"),
        [Symbol.Stop]      = new(null, "M5,5 H19 V19 H5 Z"),
        [Symbol.Loop]      = new("M4,12 V10 C4,7 6,6 8,6 H19 M16,3 L19,6 L16,9 M20,12 V14 C20,17 18,18 16,18 H5 M8,15 L5,18 L8,21"),
        [Symbol.Metronome] = new("M8.5,3 H15.5 L20,21 H4 Z M12,16 L18.5,5 M5.5,16 H18.5"),
        [Symbol.CountIn]   = new(Text: "1234"),
        [Symbol.Plus]      = new("M12,5 V19 M5,12 H19"),
        [Symbol.Minus]     = new("M5,12 H19"),
        [Symbol.Piano]     = new("M3,5 H21 V19 H3 Z M9,13 V19 M15,13 V19", "M7,5 H11 V13 H7 Z M13,5 H17 V13 H13 Z"),
        [Symbol.Mixer]     = new("M6,3 V21 M12,3 V21 M18,3 V21", "M3.5,13 H8.5 V17 H3.5 Z M9.5,6 H14.5 V10 H9.5 Z M15.5,11 H20.5 V15 H15.5 Z"),
        [Symbol.History]   = new(Circle(12, 12, 9) + "M12,7 V12 L15.5,14"),
        [Symbol.Assistant] = new(null, "M12,2 L14.2,9.8 L22,12 L14.2,14.2 L12,22 L9.8,14.2 L2,12 L9.8,9.8 Z"),
        [Symbol.Theme]     = new(Circle(12, 12, 9), "M12,3 A9,9 0 0 1 12,21 Z"),
        [Symbol.Pencil]    = new("M4,20 L5.5,15 L16,4.5 L19.5,8 L9,18.5 Z M13.5,7 L17,10.5"),
        [Symbol.Delete]    = new("M4,7 H20 M9,7 V4 H15 V7 M6,7 L7,21 H17 L18,7 M10,11 V17 M14,11 V17"),
        [Symbol.Hands]     = new(Text: "L|R"),
        [Symbol.Close]     = new("M6,6 L18,18 M18,6 L6,18"),
        [Symbol.Refresh]   = new("M19.5,9 A8,8 0 1 0 20,13 M20,3.5 V9 H14.5")
    };

    // ── Shape helpers ─────────────────────────────────────────────────

    private const double HeadRx = 4.2, HeadRy = 3.0, HeadTilt = -20;

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>A tilted notehead, as two half-ellipse arcs.</summary>
    private static string Head(double cx, double cy, double scale = 1)
    {
        double angle = HeadTilt * Math.PI / 180, rx = HeadRx * scale, ry = HeadRy * scale;
        double dx = rx * Math.Cos(angle), dy = rx * Math.Sin(angle);
        string arc = $"A{N(rx)},{N(ry)} {N(HeadTilt)} 1 1 ";
        return $"M{N(cx - dx)},{N(cy - dy)} {arc}{N(cx + dx)},{N(cy + dy)} {arc}{N(cx - dx)},{N(cy - dy)} Z ";
    }

    private const double StemTop = 3;
    private static double StemX(double cx) => cx + HeadRx * 0.9;
    private static string Stem(double cx, double cy) => $"M{N(StemX(cx))},{N(cy - 1)} V{N(StemTop)} ";

    /// <summary>The curved tails of eighth and shorter notes.</summary>
    private static string Flags(double cx, int count) => string.Concat(Enumerable.Range(0, count).Select(i =>
    {
        double x = StemX(cx), y = StemTop + i * 3.8;
        return $"M{N(x)},{N(y)} C{N(x + 1)},{N(y + 3)} {N(x + 6.5)},{N(y + 3)} {N(x + 5.5)},{N(y + 7)} ";
    }));

    private static string Circle(double cx, double cy, double r) =>
        $"M{N(cx - r)},{N(cy)} A{N(r)},{N(r)} 0 1 1 {N(cx + r)},{N(cy)} A{N(r)},{N(r)} 0 1 1 {N(cx - r)},{N(cy)} Z ";

    private static string Dot(double cx, double cy) => Circle(cx, cy, 1.7);

    // ── Rendering ─────────────────────────────────────────────────────

    // Parsed once per path; the same icons are redrawn on every hover.
    private static readonly Dictionary<string, Geometry> Parsed = [];

    private static Geometry Parse(string data) =>
        Parsed.TryGetValue(data, out var g) ? g : Parsed[data] = Geometry.Parse(data);

    public override void Render(DrawingContext ctx)
    {
        var shape = Shapes[Symbol];
        var brush = TextElement.GetForeground(this) ?? Brushes.Gray;
        double scale = Math.Min(Bounds.Width, Bounds.Height) / DesignSize;
        using var _ = ctx.PushTransform(Matrix.CreateScale(scale, scale));

        if (shape.Fill is not null) ctx.DrawGeometry(brush, null, Parse(shape.Fill));
        if (shape.Stroke is not null)
            ctx.DrawGeometry(null, new Pen(brush, StrokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
                Parse(shape.Stroke));
        if (shape.Text is null) return;
        var text = new FormattedText(shape.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), TextSize, brush);
        ctx.DrawText(text, new Point((DesignSize - text.Width) / 2, (DesignSize - text.Height) / 2));
    }
}
