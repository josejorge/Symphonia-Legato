// File: VoicesUiTests.cs
// Description: Two voices on one staff through the real window: buttons, shortcuts, clicking, moving notes and how it looks.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using FluentAssertions;
using SymphoniaLegato.Core.Models;
using Xunit;

namespace SymphoniaLegato.Desktop.Tests;

public sealed class VoicesUiTests
{
    private const RawInputModifiers Alt = RawInputModifiers.Alt, Ctrl = RawInputModifiers.Control;

    private static string Show(Measure measure, int voice) => string.Join(" ", measure.In(voice).Select(n =>
        $"{(n.IsRest ? "R" : n.Pitch!.Value.Name.ToString())}{n.Duration.Value}"));

    private static void Type(UiHarness ui, params PhysicalKey[] keys) { foreach (var key in keys) ui.Press(key); }

    [AvaloniaFact]
    public void MelodyOverHeldNotes_TypedWithTheButtons()
    {
        using var ui = new UiHarness();
        Type(ui, PhysicalKey.G, PhysicalKey.A, PhysicalKey.B, PhysicalKey.G);
        ui.ByName<Button>("Voice 1").Classes.Should().Contain("on");
        // Typing went on to the next measure; click the first one's last note to come back.
        ui.ClickNote(0, ui.Treble.GetMeasure(1)!.Notes[^1]);
        ui.Click(ui.ByName<Button>("Voice 2"));
        ui.ByName<Button>("Voice 2").Classes.Should().Contain("on");
        ui.ByName<Button>("Voice 1").Classes.Should().NotContain("on");
        ui.Press(PhysicalKey.Digit2); // half
        Type(ui, PhysicalKey.C, PhysicalKey.D);

        Show(ui.Treble.GetMeasure(1)!, 1).Should().Be("GQuarter AQuarter BQuarter GQuarter");
        Show(ui.Treble.GetMeasure(1)!, 2).Should().Be("CHalf DHalf");
        ui.Treble.GetMeasure(1)!.In(2)[0].Pitch!.Value.Octave.Should().Be(4, "voice 2 starts below the melody, not above it");
        ui.Screenshot("voices-typed");

        // Arrows walk through one voice; clicking a note changes to its voice.
        ui.ClickNote(0, ui.Treble.GetMeasure(1)!.In(1)[0]);
        ui.Editor.ActiveVoice.Should().Be(1);
        ui.Press(PhysicalKey.ArrowRight);
        ui.Editor.SelectedNoteId.Should().Be(ui.Treble.GetMeasure(1)!.In(1)[1].Id);
        ui.ClickNote(0, ui.Treble.GetMeasure(1)!.In(2)[0]);
        ui.Editor.ActiveVoice.Should().Be(2);

        for (int i = 0; i < 6; i++) ui.Press(PhysicalKey.Z, Ctrl);
        ui.Treble.GetMeasure(1)!.Notes.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void ClickingUnderANoteOfTheOtherVoice_WritesOnItsBeat()
    {
        using var ui = new UiHarness();
        Type(ui, PhysicalKey.G, PhysicalKey.A, PhysicalKey.B);
        ui.Press(PhysicalKey.Digit2, Alt);
        ui.Editor.ActiveVoice.Should().Be(2);
        var measure = ui.Treble.GetMeasure(1)!;
        var drawn = ui.Editor.LayoutResult!.Pages[0].Systems[0].Staves[0].Measures[0];
        double x = drawn.Elements.Single(e => e.NoteId == measure.Notes[2].Id).X;
        ui.ClickStaff(0, 1, -1, (x - drawn.NotesStartX) / (drawn.NotesEndX - drawn.NotesStartX));
        Show(measure, 1).Should().Be("GQuarter AQuarter BQuarter");
        Show(measure, 2).Should().Be("RHalf CQuarter");
        ui.Screenshot("voices-clicked");
    }

    [AvaloniaFact]
    public void SelectionMode_MovesTheSelectedNotes_AndBack()
    {
        using var ui = new UiHarness();
        Type(ui, PhysicalKey.C, PhysicalKey.D, PhysicalKey.E);
        var measure = ui.Treble.GetMeasure(1)!;
        ui.Press(PhysicalKey.N);
        ui.Press(PhysicalKey.ArrowLeft, RawInputModifiers.Shift); // D and E
        ui.Press(PhysicalKey.Digit2, Alt);
        Show(measure, 1).Should().Be("CQuarter RQuarter RQuarter");
        Show(measure, 2).Should().Be("RQuarter DQuarter EQuarter");
        ui.Editor.SelectedNoteIds.Should().HaveCount(2);
        ui.Press(PhysicalKey.Digit1, Alt);
        Show(measure, 1).Should().Be("CQuarter DQuarter EQuarter");
        measure.HasTwoVoices.Should().BeFalse();
    }

    [AvaloniaFact]
    public void HardCases_LookRight()
    {
        using var ui = new UiHarness();
        void Add(int bar, int voice, string pitches, NoteValue value, int dots = 0, Accidental accidental = Accidental.Natural)
        {
            var notes = pitches.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => new Pitch(Enum.Parse<NoteName>(p[..1]), accidental, p[1] - '0')).ToList();
            var note = new Note { Voice = voice, Pitch = notes.Count > 0 ? notes[0] : null, Duration = new Duration(value, dots) };
            note.ChordNotes.AddRange(notes.Skip(1));
            ui.Editor.Editor!.AddNote(ui.Treble.Id, bar, note);
        }
        // Seconds, a shared head, black over white, crossing.
        foreach (string p in new[] { "G4", "G4", "G4", "E4" }) Add(1, 1, p, NoteValue.Quarter);
        foreach (string p in new[] { "F4", "G4" }) Add(1, 2, p, NoteValue.Quarter);
        Add(1, 2, "G4", NoteValue.Half);
        // Rests, beams and dots.
        Add(2, 1, "", NoteValue.Quarter);
        foreach (string p in new[] { "C5", "D5", "E5", "F5" }) Add(2, 1, p, NoteValue.Eighth);
        Add(2, 1, "", NoteValue.Quarter);
        Add(2, 2, "C4 E4", NoteValue.Half, dots: 1);
        Add(2, 2, "", NoteValue.Quarter);
        Add(4, 2, "", NoteValue.Half);
        Add(4, 2, "C4", NoteValue.Half);
        // Accidentals and chords.
        Add(3, 1, "A4 C5", NoteValue.Half, accidental: Accidental.Sharp);
        Add(3, 1, "B4", NoteValue.Half);
        foreach (string p in new[] { "F4", "G4", "A4", "B4" }) Add(3, 2, p, NoteValue.Quarter, accidental: Accidental.Sharp);
        Add(4, 1, "E4", NoteValue.Whole);
        ui.Pump();
        ui.Editor.LayoutResult!.Pages[0].Systems[0].Staves[0].Measures[0].Elements.Should().HaveCount(7);
        ui.Screenshot("voices-hard");
    }
}
