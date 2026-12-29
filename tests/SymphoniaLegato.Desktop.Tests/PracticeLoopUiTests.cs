// File: PracticeLoopUiTests.cs
// Description: Playing chosen measures over and over: selecting them, the number boxes, the shading and Wait for me.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAssertions;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;
using Xunit;

namespace SymphoniaLegato.Desktop.Tests;

public sealed class PracticeLoopUiTests
{
    /// <summary>One whole note in each of the first three measures of four: C, D, E.</summary>
    private static UiHarness WithThreeMeasures()
    {
        var ui = new UiHarness();
        NoteName[] names = [NoteName.C, NoteName.D, NoteName.E];
        for (int i = 0; i < names.Length; i++)
            ui.Treble.GetMeasure(i + 1)!.AddNote(new Note { Pitch = new Pitch(names[i], Accidental.Natural, 4), Duration = Duration.Whole });
        ui.Editor.Editor!.MarkDirty(); // redraws
        ui.Pump();
        return ui;
    }

    private static Note NoteIn(UiHarness ui, int measure) => ui.Treble.GetMeasure(measure)!.Notes[0];

    private static void ToggleLoop(UiHarness ui) => ui.Click(ui.ByName<ToggleButton>("Loop"));

    [AvaloniaFact]
    public void Loop_TakesTheMeasuresOfTheSelectedNotes_AndShowsThem()
    {
        using var ui = WithThreeMeasures();
        ui.ClickNote(0, NoteIn(ui, 2));
        ui.Press(PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        ToggleLoop(ui);

        ui.Engine.Loop.Should().Be(new LoopRange(2, 3));
        ui.Canvas.Loop.Should().Be(new LoopRange(2, 3));
        ui.ByName<NumericUpDown>("First measure of the loop").Value.Should().Be(2);
        ui.Screenshot("loop");

        ToggleLoop(ui);
        ui.Engine.Loop.Should().BeNull();
        ui.Canvas.Loop.Should().BeNull();
    }

    [AvaloniaFact]
    public void WithoutASelection_ItLoopsTheMusic_AndRemembersTheLastRange()
    {
        using var ui = WithThreeMeasures();
        ToggleLoop(ui);
        ui.Engine.Loop.Should().Be(new LoopRange(1, 3), "measure 4 is empty");

        ui.ByName<NumericUpDown>("Last measure of the loop").Value = 2;
        ui.Pump();
        ui.Engine.Loop.Should().Be(new LoopRange(1, 2));
        ToggleLoop(ui);
        ToggleLoop(ui);
        ui.Engine.Loop.Should().Be(new LoopRange(1, 2));
    }

    [AvaloniaFact]
    public void TheNumberBoxes_NeverCross_AndDigitsTypedThereWriteNoNotes()
    {
        using var ui = WithThreeMeasures();
        string before = ui.Names(ui.Treble);
        ToggleLoop(ui);
        var first = ui.ByName<NumericUpDown>("First measure of the loop");
        var box = first.GetVisualDescendants().OfType<TextBox>().Single();
        ui.Click(box);
        box.SelectAll();
        ui.Window.KeyTextInput("4");
        ui.Press(PhysicalKey.Enter);

        ui.Engine.Loop.Should().Be(new LoopRange(4, 4));
        ui.Names(ui.Treble).Should().Be(before);
    }

    [AvaloniaFact]
    public void AnotherScore_EndsTheLoop()
    {
        using var ui = WithThreeMeasures();
        ToggleLoop(ui);
        ui.Vm.NewScoreCommand.Execute(null);
        ui.Pump();
        ui.Vm.PlaybackVm!.IsLooping.Should().BeFalse();
        ui.Engine.Loop.Should().BeNull();
        ui.Canvas.Loop.Should().BeNull();
    }

    [AvaloniaFact]
    public void Play_StartsAtTheLoop_NotAtTheNoteSelectedLast()
    {
        using var ui = WithThreeMeasures();
        ui.ClickNote(0, NoteIn(ui, 1));
        ui.Press(PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        ToggleLoop(ui);
        ui.Click(ui.ByName<Button>("Play or pause"));
        ui.Engine.State.Should().Be(PlaybackState.Playing);
        ui.Engine.LastSeek.Should().BeNull();
    }

    [AvaloniaFact]
    public void WaitForMe_GoesRoundTheLoop_AndTellsHowTheLastRoundWent()
    {
        using var ui = WithThreeMeasures();
        ToggleLoop(ui);
        ui.ByName<NumericUpDown>("First measure of the loop").Value = 2;
        ui.Pump();
        ui.Click(ui.ByName<ToggleButton>("Wait for me"));
        ui.Editor.PlaybackTick.Should().Be(4096, "the loop starts in measure 2");

        LearningUiTests.ClickKey(ui, NoteName.F, 4); // wrong
        LearningUiTests.ClickKey(ui, NoteName.D, 4);
        ui.Editor.PlaybackTick.Should().Be(8192);
        LearningUiTests.ClickKey(ui, NoteName.E, 4);

        ui.Editor.PlaybackTick.Should().Be(4096, "round again");
        ui.Vm.PianoKeyboard!.WaitForMe.Should().BeTrue();
        ui.Vm.PianoKeyboard.Hint.Should().StartWith("Round 2 (1 wrong key last time).");
        ui.Screenshot("loop-wait");
    }
}
