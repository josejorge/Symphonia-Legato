// File: NotationTile.cs
// Description: Draws a small piece of real notation on a button, with the same symbols and rules as the sheet.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Rendering;

namespace SymphoniaLegato.Desktop.Controls;

/// <summary>What a tile shows. Everything is measured in staff spaces from the staff's top line.</summary>
/// <param name="OnStaff">Draws staff lines across the tile and keeps the staff in its middle.</param>
/// <param name="Size">Small things, such as a dot over a note, are drawn larger than life.</param>
/// <param name="Label">Small text, e.g. the number of an ending, with its left edge at (0.5, LabelY).</param>
public sealed record TilePicture(IReadOnlyList<PlacedSymbol> Symbols, IReadOnlyList<Stroke> Strokes,
    bool OnStaff = false, string? Label = null, double LabelY = 0, double Size = 1)
{
    private const double StaffHeight = 4;

    /// <summary>Edges of everything drawn, with the staff's height but not its width.</summary>
    public Rect Bounds { get; } = Symbols.Select(s =>
        {
            var (left, top, right, bottom) = LelandGlyphs.Instance.Bounds(s.Symbol);
            return new Rect(new Point(s.X + left, s.Y + top), new Point(s.X + right, s.Y + bottom));
        })
        .Concat(Strokes.Select(s => new Rect(new Point(Math.Min(s.X1, s.X2), Math.Min(s.Y1, s.Y2)),
            new Point(Math.Max(s.X1, s.X2), Math.Max(s.Y1, s.Y2))).Inflate(s.Width / 2)))
        .Aggregate((a, b) => a.Union(b)) is var drawn && OnStaff
            ? new Rect(new Point(drawn.X, Math.Min(0, drawn.Y)), new Point(drawn.Right, Math.Max(StaffHeight, drawn.Bottom)))
            : drawn;
}

/// <summary>One <see cref="TilePicture"/>, centred, in the inherited foreground colour.</summary>
public sealed class NotationTile : Control
{
    private const double StaffHeight = 4, StaffMargin = 4;
    private const double StaffOpacity = 0.45; // the symbol matters, the staff only shows where it sits
    private const double LabelSize = 1.9;

    public static readonly StyledProperty<TilePicture?> PictureProperty =
        AvaloniaProperty.Register<NotationTile, TilePicture?>(nameof(Picture));
    /// <summary>Pixels per staff space; less if the picture would not fit.</summary>
    public static readonly StyledProperty<double> SpaceProperty =
        AvaloniaProperty.Register<NotationTile, double>(nameof(Space), 5.5);

    public TilePicture? Picture { get => GetValue(PictureProperty); set => SetValue(PictureProperty, value); }
    public double Space { get => GetValue(SpaceProperty); set => SetValue(SpaceProperty, value); }

    static NotationTile() => AffectsRender<NotationTile>(PictureProperty, SpaceProperty, TextElement.ForegroundProperty);

    /// <summary>Size of a staff space and where the staff's top line begins, in a tile of this size.</summary>
    public static (double Space, Point Origin) Place(TilePicture picture, double space, Size tile)
    {
        var box = picture.Bounds;
        double sp = Math.Min(space * picture.Size, Math.Min(tile.Width / box.Width, tile.Height / box.Height));
        // Staves line up from tile to tile, unless the picture is too tall for that.
        double middle = picture.OnStaff ? StaffHeight / 2 : box.Center.Y;
        double reach = Math.Max(middle - box.Top, box.Bottom - middle);
        if (reach * sp > tile.Height / 2) middle = box.Center.Y;
        return (sp, new Point(tile.Width / 2 - box.Center.X * sp, tile.Height / 2 - middle * sp));
    }

    public override void Render(DrawingContext ctx)
    {
        if (Picture is not { } picture) return;
        var ink = TextElement.GetForeground(this) ?? Brushes.Gray;
        var (sp, origin) = Place(picture, Space, Bounds.Size);

        void Line(Stroke s) => ctx.DrawLine(new Pen(ink, Math.Max(1, s.Width * sp)),
            origin + new Point(s.X1, s.Y1) * sp, origin + new Point(s.X2, s.Y2) * sp);

        if (picture.OnStaff)
            using (ctx.PushOpacity(StaffOpacity))
                for (int line = 0; line <= StaffHeight; line++)
                {
                    double y = origin.Y + line * sp;
                    ctx.DrawLine(new Pen(ink), new Point(StaffMargin, y), new Point(Bounds.Width - StaffMargin, y));
                }
        foreach (var stroke in picture.Strokes) Line(stroke);
        foreach (var symbol in picture.Symbols)
        {
            double scale = sp / IMusicGlyphs.UnitsPerSpace * symbol.Scale;
            using (ctx.PushTransform(Matrix.CreateScale(scale, scale)
                                     * Matrix.CreateTranslation(origin.X + symbol.X * sp, origin.Y + symbol.Y * sp)))
                ctx.DrawGeometry(ink, null, SymbolShapes.Of(symbol.Symbol));
        }
        if (picture.Label is null) return;
        var text = new FormattedText(picture.Label, System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), LabelSize * sp, ink);
        ctx.DrawText(text, origin + new Point(0.5, picture.LabelY) * sp);
    }
}
