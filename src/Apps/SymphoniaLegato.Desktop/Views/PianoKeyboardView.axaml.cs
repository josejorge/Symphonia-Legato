// File: PianoKeyboardView.axaml.cs
// Description: Code-behind for the on-screen piano keyboard view.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.1.0

using Avalonia.Controls;
using SymphoniaLegato.Desktop.Controls;
using SymphoniaLegato.Desktop.ViewModels;

namespace SymphoniaLegato.Desktop.Views;

public sealed partial class PianoKeyboardView : UserControl
{
    private PianoKeyboardViewModel? _vm;

    public PianoKeyboardView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.KeyStateChanged -= OnKeyStateChanged;
            _vm = DataContext as PianoKeyboardViewModel;
            if (_vm is not null) _vm.KeyStateChanged += OnKeyStateChanged;
        };
    }

    private void OnKeyStateChanged(object? sender, EventArgs e) => Keyboard.InvalidateVisual();

    private async void OnKeyPressed(object? sender, PianoKeyPressedEventArgs e)
    {
        if (DataContext is PianoKeyboardViewModel vm)
            await vm.PressKeyCommand.ExecuteAsync(e.Key);
    }
}
