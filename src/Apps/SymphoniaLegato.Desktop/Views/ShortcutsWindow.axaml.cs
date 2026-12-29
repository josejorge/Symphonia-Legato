// File: ShortcutsWindow.axaml.cs
// Description: Code-behind for the Keyboard Shortcuts dialog window.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-09-15
// Last edit date: 2026-12-28
// Version: 1.1.0

using Avalonia.Controls;
using SymphoniaLegato.Desktop.ViewModels;

namespace SymphoniaLegato.Desktop.Views;

public sealed partial class ShortcutsWindow : Window
{
    public ShortcutsWindow()
    {
        InitializeComponent();
    }

    public ShortcutsWindow(ShortcutsViewModel vm) : this()
    {
        DataContext = vm;
        vm.CloseRequested += OnCloseRequested;

        // The view model outlives this window: stay subscribed and every later opening
        // would also trigger all the earlier, closed windows.
        Closed += (_, _) =>
        {
            vm.CloseRequested -= OnCloseRequested;
        };
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();
}
