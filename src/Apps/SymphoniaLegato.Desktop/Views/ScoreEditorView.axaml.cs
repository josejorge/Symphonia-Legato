// File: ScoreEditorView.axaml.cs
// Description: Code-behind for the main score-editing canvas view.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.3.1

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using SymphoniaLegato.Rendering;
using SymphoniaLegato.Desktop.ViewModels;

namespace SymphoniaLegato.Desktop.Views;

public sealed partial class ScoreEditorView : UserControl
{
    private ScoreEditorViewModel? _vm;

    public ScoreEditorView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null)
            {
                _vm.PropertyChanged -= OnViewModelChanged;
                _vm.MeasureRevealed -= OnMeasureRevealed;
            }
            _vm = DataContext as ScoreEditorViewModel;
            if (_vm is null) return;
            _vm.PropertyChanged += OnViewModelChanged;
            _vm.MeasureRevealed += OnMeasureRevealed;
        };
    }

    /// <summary>Scrolls to a line that was just added.</summary>
    private void OnMeasureRevealed(object? sender, int measure) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (ScoreCanvas.GetLineBounds(measure) is { } bounds) ScoreCanvas.BringIntoView(bounds);
        }, DispatcherPriority.Background);

    /// <summary>Keeps the selected note visible when navigating or typing.</summary>
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ScoreEditorViewModel.SelectedNoteId)) return;
        // After layout, so a page that was just added already counts.
        Dispatcher.UIThread.Post(() =>
        {
            if (_vm?.SelectedNoteId is { } id && ScoreCanvas.GetNoteBounds(id) is { } bounds)
                ScoreCanvas.BringIntoView(bounds);
        }, DispatcherPriority.Background);
    }

    private void OnNoteClicked(object? sender, NoteClickedEventArgs e)
    {
        if (DataContext is not ScoreEditorViewModel vm) return;
        if (e.Extend) vm.ExtendSelectionTo(e.StaffId, e.MeasureNumber, e.NoteId);
        else vm.ClickNote(e.StaffId, e.MeasureNumber, e.NoteId);
    }

    private void OnStaffPositionClicked(object? sender, StaffPositionClickedEventArgs e)
    {
        if (DataContext is not ScoreEditorViewModel vm) return;
        if (e.Extend)
        {
            vm.ExtendSelectionTo(e.StaffId, e.MeasureNumber, e.ChordNoteId, e.InsertIndex);
            return;
        }
        vm.EnterNoteAtPosition(e.StaffId, e.MeasureNumber, e.StaffPosition, e.Clef, e.KeySignature,
            e.InsertIndex, e.ChordNoteId, e.Beat);
    }

    // Auto-scroll vertically so the playback cursor stays comfortably in view.
    private void OnPlaybackCursorMoved(object? sender, double cursorCenterY)
    {
        if (Scroller is null) return;
        double viewTop    = Scroller.Offset.Y;
        double viewHeight  = Scroller.Viewport.Height;
        double margin      = viewHeight * 0.2;

        double target = viewTop;
        if (cursorCenterY < viewTop + margin)
            target = cursorCenterY - margin;
        else if (cursorCenterY > viewTop + viewHeight - margin)
            target = cursorCenterY - viewHeight + margin;

        double maxY = Math.Max(0, Scroller.Extent.Height - viewHeight);
        target = Math.Clamp(target, 0, maxY);
        if (Math.Abs(target - viewTop) > 1)
            Scroller.Offset = Scroller.Offset.WithY(target);
    }
}
