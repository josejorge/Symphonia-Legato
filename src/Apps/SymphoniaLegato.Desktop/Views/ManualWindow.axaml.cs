// File: ManualWindow.axaml.cs
// Description: Loads USER_MANUAL.md from the application folder into the manual window.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia.Controls;

namespace SymphoniaLegato.Desktop.Views;

public sealed partial class ManualWindow : Window
{
    /// <summary>Copied next to the executable by the project file.</summary>
    private const string ManualFile = "USER_MANUAL.md";

    public ManualWindow()
    {
        InitializeComponent();
        string path = Path.Combine(AppContext.BaseDirectory, ManualFile);
        ManualText.Text = File.Exists(path) ? File.ReadAllText(path) : "The manual was not found next to the application.";
    }
}
