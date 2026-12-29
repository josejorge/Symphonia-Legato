// File: PianoKeyboardControl.cs
// Description: Avalonia control drawing the on-screen piano keyboard — white/black keys with hover and press highlights.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.3.0

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.Desktop.ViewModels;
using SymphoniaLegato.Rendering;

namespace SymphoniaLegato.Desktop.Controls;

public sealed class PianoKeyPressedEventArgs(PianoKey key, bool addToChord) : EventArgs
{
    public PianoKey Key { get; } = key;
    /// <summary>Shift was held: stack the key onto the selected note.</summary>
    public bool AddToChord { get; } = addToChord;
}

/// <summary>
/// Custom piano keyboard rendered with Avalonia's DrawingContext.
/// Draws white + black keys with hover and press highlights.
/// </summary>
public sealed class PianoKeyboardControl : Control
{
    public static readonly StyledProperty<System.Collections.ObjectModel.ObservableCollection<PianoKey>?> KeysProperty =
        AvaloniaProperty.Register<PianoKeyboardControl, System.Collections.ObjectModel.ObservableCollection<PianoKey>?>(nameof(Keys));

    public System.Collections.ObjectModel.ObservableCollection<PianoKey>? Keys
    {
        get => GetValue(KeysProperty);
        set => SetValue(KeysProperty, value);
    }

    public event EventHandler<PianoKeyPressedEventArgs>? KeyPressed;

    private PianoKey? _hoveredKey;
    private PianoKey? _pressedKey;

    private static readonly IBrush WhiteKeyBrush   = new SolidColorBrush(Color.FromRgb(238, 238, 234));
    private static readonly IBrush BlackKeyBrush   = new SolidColorBrush(Color.FromRgb(25, 25, 25));
    private static readonly IBrush PressedWhite    = new SolidColorBrush(Color.FromRgb(100, 149, 237));
    private static readonly IBrush PressedBlack    = new SolidColorBrush(Color.FromRgb(60, 100, 180));
    private static readonly IBrush HoverBrush      = new SolidColorBrush(Color.FromArgb(80, 200, 220, 255));
    private static readonly IBrush HighlightBrush  = new SolidColorBrush(Color.FromArgb(200, 100, 200, 100));
    // Learning mode: the colours used for each hand on the sheet, and paler ones for "next".
    private static readonly IBrush WrongBrush      = new SolidColorBrush(Color.FromRgb(240, 150, 20));
    private static readonly IBrush RightBrush = ScoreCanvas.RightHandBrush, LeftBrush = ScoreCanvas.LeftHandBrush;
    private const double NextOnWhite = 0.28, NextOnBlack = 0.6;
    private const double FingerSize = 15;
    private static readonly IBrush GapBrush        = new SolidColorBrush(Color.FromRgb(90, 90, 90));
    private static readonly IBrush LabelBrush      = new SolidColorBrush(Color.FromRgb(110, 110, 110));
    private const double LabelSize = 10, LabelBottomMargin = 4;
    private static readonly Pen   KeyBorderPen     = new(Brushes.Gray, 0.8);

    static PianoKeyboardControl() =>
        KeysProperty.Changed.AddClassHandler<PianoKeyboardControl>((s, _) => s.InvalidateVisual());

    public PianoKeyboardControl()
    {
        this.AddHandler(PointerMovedEvent,    OnPointerMoved);
        this.AddHandler(PointerPressedEvent,  OnPointerPressed);
        this.AddHandler(PointerReleasedEvent, OnPointerReleased);
        this.AddHandler(PointerExitedEvent,   OnPointerExited);
    }

    public override void Render(DrawingContext ctx)
    {
        var keys = Keys;
        if (keys is null || keys.Count == 0) return;

        double w = Bounds.Width;
        double h = Bounds.Height;
        // Fills the hairline gaps between keys, so a click there still counts.
        ctx.FillRectangle(GapBrush, new Rect(0, 0, w, h));

        var whites = keys.Where(k => !k.IsBlack).ToList();
        if (whites.Count == 0) return;

        double wKeyW = w / whites.Count;
        double bKeyW = wKeyW * 0.6;
        double bKeyH = h * 0.62;

        // White keys
        for (int i = 0; i < whites.Count; i++)
        {
            var key = whites[i];
            var rect = new Rect(i * wKeyW + 0.5, 0, wKeyW - 1, h - 0.5);
            IBrush fill = key.IsWrong       ? WrongBrush
                        : key.Lit != Hand.Unassigned ? HandBrush(key.Lit)
                        : key.IsPressed     ? PressedWhite
                        : key.IsHighlighted ? HighlightBrush
                        : WhiteKeyBrush;
            ctx.FillRectangle(fill, rect);
            DrawNext(ctx, key, rect, NextOnWhite);
            ctx.DrawRectangle(KeyBorderPen, rect);
            if (_hoveredKey == key)
                ctx.FillRectangle(HoverBrush, rect);

            // Name every C (C4 = middle C), the usual way to find your place.
            if (DrawGuide(ctx, key, rect)) continue;
            if (key.Pitch.Name != NoteName.C) continue;
            var label = new FormattedText(key.Pitch.ToString(), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface.Default, LabelSize, LabelBrush);
            ctx.DrawText(label, new Point(rect.Center.X - label.Width / 2, h - label.Height - LabelBottomMargin));
        }

        // Black keys
        for (int i = 0; i < whites.Count - 1; i++)
        {
            var white = whites[i];
            var blackKey = keys.FirstOrDefault(k =>
                k.IsBlack && k.Pitch.MidiNumber == white.Pitch.MidiNumber + 1);
            if (blackKey is null) continue;

            double bx = (i + 0.65) * wKeyW;
            var bRect = new Rect(bx, 0, bKeyW, bKeyH);
            IBrush fill = blackKey.IsWrong ? WrongBrush
                        : blackKey.Lit != Hand.Unassigned ? HandBrush(blackKey.Lit)
                        : blackKey.IsPressed ? PressedBlack
                        : blackKey.IsHighlighted ? HighlightBrush
                        : BlackKeyBrush;
            ctx.FillRectangle(fill, bRect);
            DrawNext(ctx, blackKey, bRect, NextOnBlack);
            DrawGuide(ctx, blackKey, bRect);
            if (_hoveredKey == blackKey)
                ctx.FillRectangle(HoverBrush, bRect);
        }
    }

    private static IBrush HandBrush(Hand hand) => hand == Hand.Left ? LeftBrush : RightBrush;

    /// <summary>Tints a key that is pressed next, unless it is lit already.</summary>
    private static void DrawNext(DrawingContext ctx, PianoKey key, Rect rect, double opacity)
    {
        if (key.Next == Hand.Unassigned || key.Lit != Hand.Unassigned || key.IsWrong) return;
        using (ctx.PushOpacity(opacity)) ctx.FillRectangle(HandBrush(key.Next), rect);
    }

    /// <summary>Writes the finger, or else the note's name, on a lit key.</summary>
    private static bool DrawGuide(DrawingContext ctx, PianoKey key, Rect rect)
    {
        if (key.Lit == Hand.Unassigned) return false;
        string name = key.Pitch.Name + (key.IsBlack ? "♯" : "");
        var text = new FormattedText(key.Finger > 0 ? key.Finger.ToString(CultureInfo.InvariantCulture) : name,
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, FingerSize, Brushes.White);
        ctx.DrawText(text, new Point(rect.Center.X - text.Width / 2, rect.Bottom - text.Height - LabelBottomMargin));
        return true;
    }

    private PianoKey? HitTest(Point pos)
    {
        var keys = Keys;
        if (keys is null) return null;

        var whites = keys.Where(k => !k.IsBlack).ToList();
        if (whites.Count == 0) return null;

        double w = Bounds.Width;
        double h = Bounds.Height;
        double wKeyW = w / whites.Count;
        double bKeyW = wKeyW * 0.6;
        double bKeyH = h * 0.62;

        if (pos.Y < bKeyH)
        {
            for (int i = 0; i < whites.Count - 1; i++)
            {
                double bx = (i + 0.65) * wKeyW;
                if (pos.X >= bx && pos.X <= bx + bKeyW)
                {
                    var white = whites[i];
                    return keys.FirstOrDefault(k =>
                        k.IsBlack && k.Pitch.MidiNumber == white.Pitch.MidiNumber + 1);
                }
            }
        }

        int idx = (int)(pos.X / wKeyW);
        return idx >= 0 && idx < whites.Count ? whites[idx] : null;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        _hoveredKey = HitTest(e.GetPosition(this));
        InvalidateVisual();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _pressedKey = HitTest(e.GetPosition(this));
        if (_pressedKey is not null)
        {
            _pressedKey.IsPressed = true;
            KeyPressed?.Invoke(this, new PianoKeyPressedEventArgs(_pressedKey, e.KeyModifiers.HasFlag(KeyModifiers.Shift)));
            InvalidateVisual();
        }
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressedKey is not null)
        {
            _pressedKey.IsPressed = false;
            _pressedKey = null;
            InvalidateVisual();
        }
    }

    private void OnPointerExited(object? sender, PointerEventArgs e)
    {
        _hoveredKey = null;
        InvalidateVisual();
    }
}
