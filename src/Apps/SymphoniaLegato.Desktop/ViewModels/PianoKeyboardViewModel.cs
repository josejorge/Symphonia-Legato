// File: PianoKeyboardViewModel.cs
// Description: View model for the on-screen piano keyboard — key layout (PianoKey) and press/preview handling.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.3.0

using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Desktop.ViewModels;

public sealed class PianoKey
{
    public Pitch Pitch { get; init; }
    public bool IsBlack { get; init; }
    public bool IsPressed { get; set; }
    public bool IsHighlighted { get; set; }

    // Learning mode. "Unassigned" means the key is not lit.
    /// <summary>The hand that should be pressing this key now.</summary>
    public Hand Lit { get; set; }
    /// <summary>The hand that presses this key next.</summary>
    public Hand Next { get; set; }
    /// <summary>Finger for a lit key, or 0.</summary>
    public int Finger { get; set; }
    /// <summary>Pressed, but not what the music asks for.</summary>
    public bool IsWrong { get; set; }
}

public sealed partial class PianoKeyboardViewModel : ViewModelBase
{
    private readonly IPlaybackEngine _engine;

    [ObservableProperty] private int _startOctave = 2;
    [ObservableProperty] private int _octaveCount = 5;

    public ObservableCollection<PianoKey> Keys { get; } = [];

    public PianoKeyboardViewModel(IPlaybackEngine engine)
    {
        _engine = engine;
        _engine.NotePlayed += OnNotePlayed;
        _engine.PositionChanged += (_, e) => Dispatcher.UIThread.Post(() => Follow(e.Position));
        BuildKeys();
    }

    partial void OnStartOctaveChanged(int value) => BuildKeys();
    partial void OnOctaveCountChanged(int value) => BuildKeys();

    private void BuildKeys()
    {
        Keys.Clear();
        for (int oct = StartOctave; oct < StartOctave + OctaveCount; oct++)
        {
            foreach (NoteName name in Enum.GetValues<NoteName>())
            {
                Keys.Add(new PianoKey
                {
                    Pitch = new Pitch(name, Accidental.Natural, oct),
                    IsBlack = false
                });

                // A black key (sharp) follows C, D, F, G, A — but not E or B.
                if (name is NoteName.C or NoteName.D or NoteName.F or NoteName.G or NoteName.A)
                {
                    Keys.Add(new PianoKey
                    {
                        Pitch = new Pitch(name, Accidental.Sharp, oct),
                        IsBlack = true
                    });
                }
            }
        }
    }

    /// <summary>Writes a played key into the score (second argument: add to the chord) and
    /// returns whether it did. Set by <c>MainWindowViewModel</c>. Writing a note also
    /// sounds it, so the key itself only sounds when nothing was written.</summary>
    public Func<Pitch, bool, bool>? WriteNote { get; set; }

    public async Task PlayKeyAsync(PianoKey key, bool asChord = false)
    {
        // While learning, keys are for playing, not for editing the sheet.
        if (IsLearning)
        {
            if (WaitForMe) Press(key);
            else await _engine.PreviewNoteAsync(key.Pitch);
            return;
        }
        if (WriteNote?.Invoke(key.Pitch, asChord) != true)
            await _engine.PreviewNoteAsync(key.Pitch);
    }

    /// <summary>How long a key stays lit after its note starts.</summary>
    private const int HighlightMs = 200;

    /// <summary>Raised on the UI thread when a key's lit state changes and needs repainting.</summary>
    public event EventHandler? KeyStateChanged;

    // The engine raises this on its own thread; keys are only touched on the UI thread.
    private void OnNotePlayed(object? sender, NotePlayedEventArgs e) =>
        Dispatcher.UIThread.Post(async () =>
        {
            var key = Keys.FirstOrDefault(k => k.Pitch.MidiNumber == e.Pitch.MidiNumber);
            if (key is null || IsLearning) return; // learning mode has its own lights
            key.IsHighlighted = true;
            KeyStateChanged?.Invoke(this, EventArgs.Empty);
            await Task.Delay(HighlightMs);
            key.IsHighlighted = false;
            KeyStateChanged?.Invoke(this, EventArgs.Empty);
        });
}
