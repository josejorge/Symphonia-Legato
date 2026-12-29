// File: VoicePerformanceTests.cs
// Description: How two voices on one staff are played: together, with ties of their own, and as one key where they meet.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using FluentAssertions;
using SymphoniaLegato.Core.Models;
using Xunit;

namespace SymphoniaLegato.Core.Tests;

public sealed class VoicePerformanceTests
{
    private static Note N(NoteName name, NoteValue value, int voice, bool tied = false) =>
        new() { Voice = voice, Pitch = new Pitch(name, Accidental.Natural, 4), Duration = new Duration(value), IsTiedTo = tied };

    private static List<(int Midi, int Start, int End)> Play(params Note[] notes)
    {
        var staff = new Staff();
        var measure = staff.GetOrAddMeasure(1, TimeSignature.Common);
        foreach (var note in notes) measure.AddNote(note);
        return Performance.Of(staff, PlaybackOrder.Of(staff.Measures)).Select(n => (n.Midi, n.Start, n.End)).ToList();
    }

    [Fact]
    public void MelodyOverAHeldNote_SoundsTogether() =>
        Play(N(NoteName.E, NoteValue.Quarter, 1), N(NoteName.F, NoteValue.Quarter, 1), N(NoteName.C, NoteValue.Whole, 2))
            .Should().Equal((60, 0, 4096), (64, 0, 1024), (65, 1024, 2048));

    [Fact]
    public void ATie_IsNotInterruptedByTheOtherVoice() =>
        Play(N(NoteName.E, NoteValue.Quarter, 1), N(NoteName.F, NoteValue.Quarter, 1),
                N(NoteName.C, NoteValue.Quarter, 2, tied: true), N(NoteName.C, NoteValue.Quarter, 2))
            .Should().Equal((60, 0, 2048), (64, 0, 1024), (65, 1024, 2048));

    [Fact]
    public void TheSameKeyInBothVoices_IsPressedOnce_AndHeldForTheLonger() =>
        Play(N(NoteName.C, NoteValue.Quarter, 1), N(NoteName.C, NoteValue.Half, 2)).Should().Equal((60, 0, 2048));

    [Fact]
    public void AKeyStruckAgainWhileHeld_IsReleasedFirst_AndThenStaysDown() =>
        Play(N(NoteName.E, NoteValue.Quarter, 1), N(NoteName.C, NoteValue.Quarter, 1), N(NoteName.C, NoteValue.Whole, 2))
            .Should().Equal((60, 0, 1024), (64, 0, 1024), (60, 1024, 4096));

    [Fact]
    public void ANoteWithoutAVoice_IsInTheFirst() => new Note().Voice.Should().Be(1);
}
