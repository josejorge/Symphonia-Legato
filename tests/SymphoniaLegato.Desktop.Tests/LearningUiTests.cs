// File: LearningUiTests.cs
// Description: Drives the learning mode in the real window: lit keys during playback, and waiting for the right key.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.1

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAssertions;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.Desktop.Controls;
using Xunit;

namespace SymphoniaLegato.Desktop.Tests;

public sealed class LearningUiTests
{
    /// <summary>C4 + D4 in the right hand, C3 (half note) in the left; D4 has a finger number.</summary>
    private static UiHarness WithNotes()
    {
        var ui = new UiHarness();
        ui.Press(PhysicalKey.C);
        ui.Press(PhysicalKey.D);
        ui.Treble.GetMeasure(1)!.Notes[1].Fingering = 2;
        ui.Bass.GetMeasure(1)!.AddNote(new Note { Pitch = new Pitch(NoteName.C, Accidental.Natural, 3), Duration = Duration.Half });
        ui.Vm.PlaybackVm!.StartTick = 0;
        ui.Pump();
        return ui;
    }

    private static string Lit(UiHarness ui) => string.Join(" ", ui.Vm.PianoKeyboard!.Keys
        .Where(k => k.Lit != Hand.Unassigned).Select(k => $"{k.Pitch}:{k.Lit}"));

    internal static void ClickKey(UiHarness ui, NoteName name, int octave)
    {
        var piano = ui.Window.GetVisualDescendants().OfType<PianoKeyboardControl>().Single();
        var whites = piano.Keys!.Where(k => !k.IsBlack).ToList();
        int index = whites.FindIndex(k => k.Pitch.Name == name && k.Pitch.Octave == octave);
        double width = piano.Bounds.Width / whites.Count;
        ui.ClickAt(piano.TranslatePoint(new Point((index + 0.4) * width, piano.Bounds.Height * 0.85), ui.Window)!.Value);
    }

    [AvaloniaFact]
    public void KeysStayLit_WhileTheirNoteLasts()
    {
        using var ui = WithNotes();
        ui.Click(ui.ByName<ToggleButton>("Learning mode"));
        ui.Click(ui.ByName<Button>("Play or pause"));
        double beat = 60.0 / ui.Score.InitialTempo;

        ui.Engine.RaisePosition(TimeSpan.FromSeconds(beat * 0.5));
        ui.Pump();
        Lit(ui).Should().Be("C3:Left C4:Right");
        ui.Vm.PianoKeyboard!.Keys.Single(k => k.Next != Hand.Unassigned).Pitch.ToString().Should().Be("D4");
        ui.Screenshot("learning-follow");

        ui.Engine.RaisePosition(TimeSpan.FromSeconds(beat * 1.2));
        ui.Pump();
        Lit(ui).Should().Be("C3:Left D4:Right", "the left hand holds its half note");

        ui.Vm.PianoKeyboard.HandChoice = 1;
        ui.Engine.RaisePosition(TimeSpan.FromSeconds(beat * 1.3));
        ui.Pump();
        Lit(ui).Should().Be("D4:Right");

        ui.Click(ui.ByName<Button>("Stop"));
        Lit(ui).Should().BeEmpty();
    }

    [AvaloniaFact]
    public void WaitForMe_MovesOnlyWhenTheRightKeysArePressed_AndNeverEditsTheSheet()
    {
        using var ui = WithNotes();
        string before = ui.Names(ui.Treble);
        ui.Click(ui.ByName<ToggleButton>("Wait for me"));
        var piano = ui.Vm.PianoKeyboard!;
        piano.IsLearning.Should().BeTrue();
        Lit(ui).Should().Be("C3:Left C4:Right");
        ui.Editor.PlaybackTick.Should().Be(0);

        ClickKey(ui, NoteName.E, 4); // wrong
        Lit(ui).Should().Be("C3:Left C4:Right");
        ui.Screenshot("learning-wrong");
        ClickKey(ui, NoteName.C, 4);
        Lit(ui).Should().Be("C3:Left", "the other key of the pair is still wanted");
        ClickKey(ui, NoteName.C, 3);
        Lit(ui).Should().Be("D4:Right");
        ui.Editor.PlaybackTick.Should().Be(1024);
        ui.Screenshot("learning-wait");
        ClickKey(ui, NoteName.D, 4);

        piano.WaitForMe.Should().BeFalse();
        piano.Hint.Should().Be("Finished, with 1 wrong key.");
        ui.Names(ui.Treble).Should().Be(before);
    }

    [AvaloniaFact]
    public void PractisingOneHand_TheAppPlaysTheOther()
    {
        using var ui = WithNotes();
        ui.Vm.PianoKeyboard!.HandChoice = 1;
        ui.Click(ui.ByName<ToggleButton>("Wait for me"));
        Lit(ui).Should().Be("C4:Right");
        ui.Engine.Previewed.Clear();

        ClickKey(ui, NoteName.C, 4);

        ui.Engine.Previewed.Select(p => p.ToString()).Should().Equal("C4", "C3");
        Lit(ui).Should().Be("D4:Right");
    }

    [AvaloniaFact]
    public void Play_EndsTheWait_AndASongWithHighNotesGetsMoreKeys()
    {
        using var ui = WithNotes();
        ui.Treble.GetMeasure(1)!.AddNote(new Note { Pitch = new Pitch(NoteName.C, Accidental.Natural, 7), Duration = Duration.Quarter });
        ui.Click(ui.ByName<ToggleButton>("Wait for me"));
        ui.Vm.PianoKeyboard!.Keys.Should().Contain(k => k.Pitch.MidiNumber == 96);

        ui.Click(ui.ByName<Button>("Play or pause"));

        ui.Vm.PianoKeyboard.WaitForMe.Should().BeFalse();
        ui.Vm.PianoKeyboard.IsLearning.Should().BeTrue();
        ui.Engine.State.Should().Be(Core.Interfaces.PlaybackState.Playing);
    }
}
