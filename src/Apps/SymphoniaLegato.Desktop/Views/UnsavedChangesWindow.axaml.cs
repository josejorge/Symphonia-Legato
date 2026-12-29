// File: UnsavedChangesWindow.axaml.cs
// Description: Code-behind for the unsaved-changes question; the answer is the dialog result.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia.Controls;
using Avalonia.Interactivity;
using SymphoniaLegato.Desktop.ViewModels;

namespace SymphoniaLegato.Desktop.Views;

public sealed partial class UnsavedChangesWindow : Window
{
    private bool _answered;

    public UnsavedChangesWindow() => InitializeComponent();

    private void Answer(UnsavedChoice choice) { _answered = true; Close(choice); }
    private void OnSave(object? sender, RoutedEventArgs e)    => Answer(UnsavedChoice.Save);
    private void OnDiscard(object? sender, RoutedEventArgs e) => Answer(UnsavedChoice.Discard);
    private void OnCancel(object? sender, RoutedEventArgs e)  => Answer(UnsavedChoice.Cancel);

    /// <summary>Closing with the title-bar X means "cancel". Without this the dialog
    /// result would be the enum's default, Save.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_answered) return;
        e.Cancel = true;
        Answer(UnsavedChoice.Cancel);
    }
}
