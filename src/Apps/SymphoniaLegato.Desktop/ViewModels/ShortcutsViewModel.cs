// File: ShortcutsViewModel.cs
// Description: View model for the Keyboard Shortcuts dialog (Help menu) — a static, grouped list of every shortcut actually wired in the app, cross-checked against MainWindow.OnKeyDown and MainWindow.axaml's Command bindings rather than just copied from InputGesture labels (one of which, Loop, turned out to be decorative-only — see docs/BUGS.md).
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-09-15
// Last edit date: 2026-12-28
// Version: 1.2.3

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SymphoniaLegato.Desktop.ViewModels;

public sealed record ShortcutEntry(string Keys, string Description);

public sealed record ShortcutGroup(string Title, IReadOnlyList<ShortcutEntry> Items);

public sealed partial class ShortcutsViewModel : ViewModelBase
{
    public IReadOnlyList<ShortcutGroup> Groups { get; } =
    [
        new ShortcutGroup("File", [
            new("Ctrl+N", "New score"),
            new("Ctrl+O", "Open..."),
            new("Ctrl+S", "Save"),
            new("Ctrl+Shift+S", "Save As..."),
            new("Alt+F4", "Exit"),
        ]),
        new ShortcutGroup("Edit", [
            new("Ctrl+Z", "Undo"),
            new("Ctrl+Y / Ctrl+Shift+Z", "Redo"),
            new("Ctrl+X / C / V", "Cut, copy, paste the selected notes"),
            new("Shift+click / Shift+← →", "Select several notes on a staff"),
            new("Ctrl+A", "Select every note on the staff"),
            new("Ctrl+Shift+P", "Score Properties..."),
        ]),
        new ShortcutGroup("View", [
            new("Ctrl+=", "Zoom in"),
            new("Ctrl+-", "Zoom out"),
            new("Ctrl+0", "Zoom reset"),
            new("Ctrl+Shift+G", "Toggle Git History panel"),
            new("Ctrl+Shift+M", "Toggle Metronome panel"),
            new("Ctrl+Shift+A", "Toggle AI Assistant panel"),
            new("Ctrl+Shift+Y", "Cloud Sync Settings..."),
        ]),
        new ShortcutGroup("Note entry (anywhere except a text box, e.g. the API key field)", [
            new("A – G", "Enter a note (octave nearest the previous note)"),
            new("Shift+A – G", "Add a pitch to the selected note (chord entry)"),
            new("1 – 6", "Set duration: whole, half, quarter, eighth, 16th, 32nd"),
            new("Q / W", "Make the selected note shorter / longer"),
            new("R", "Toggle rest"),
            new(".", "Toggle dot"),
            new("Ctrl+3", "Triplets on / off; in selection mode, makes the selected note a triplet"),
            new("Ctrl+2, 4 – 7", "The same for groups of 2, 4, 5, 6 or 7 notes"),
            new("Alt+1, Alt+2", "Enter notes in voice 1 or 2; in selection mode, moves the selected notes there"),
            new("N", "Switch between note entry and selection mode"),
            new("S", "Slur: start at the selected note, then click its end (or select it and press S)"),
            new("T", "Tie the selected note to the next one (again to remove)"),
            new("Delete / Backspace", "Delete the selected note"),
            new("Piano key / Shift+piano key", "Write that note / add it to the selected note's chord"),
            new("Ctrl+Enter", "Add a new line of music at the end"),
        ]),
        new ShortcutGroup("Navigation and pitch", [
            new("← / →", "Previous / next note, across bar lines"),
            new("Ctrl+← / Ctrl+→", "Previous / next measure"),
            new("Alt+↑ / Alt+↓", "Staff above / below"),
            new("Home / End", "First / last note of the staff"),
            new("↑ / ↓", "Move the selected note one step"),
            new("Ctrl+↑ / Ctrl+↓", "Move the selected note one octave"),
        ]),
        new ShortcutGroup("Playback", [
            new("Space", "Play / Pause"),
            new("Escape", "Cancel a slur in progress, otherwise stop"),
            new("L", "Loop the measures of the selected notes, or the whole piece (again to stop looping)"),
        ]),
        new ShortcutGroup("Help", [new("F1", "User manual")]),
    ];

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);

    public event EventHandler? CloseRequested;
}
