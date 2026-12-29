// File: PerformanceTests.cs
// Description: Tests which keys are played, when, and with which hand.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using FluentAssertions;
using SymphoniaLegato.Core.Models;
using Xunit;

namespace SymphoniaLegato.Core.Tests;

public sealed class PerformanceTests
{
    private static Note N(NoteName name, int octave = 4) => new() { Pitch = new Pitch(name, Accidental.Natural, octave), Duration = Duration.Quarter };

    [Fact]
    public void Notes_GetTheirHandFromTheStaff_UnlessMarked()
    {
        var score = Score.CreatePianoScore("Hands");
        var (treble, bass) = (score.Parts[0].Staves[0], score.Parts[0].Staves[1]);
        treble.GetOrAddMeasure(1, TimeSignature.Common).AddNote(N(NoteName.E));
        var crossed = N(NoteName.F);
        (crossed.Hand, crossed.Fingering) = (Hand.Left, 2);
        treble.GetMeasure(1)!.AddNote(crossed);
        bass.GetOrAddMeasure(1, TimeSignature.Common).AddNote(N(NoteName.C, 3));

        Performance.Of(score, PlaybackOrder.Of(score)).Select(n => (n.Midi, n.Start, n.Hand, n.Finger)).Should().Equal(
            (48, 0, Hand.Left, 0), (64, 0, Hand.Right, 0), (65, 1024, Hand.Left, 2));
    }

    [Fact]
    public void TiesAreOneNote_AndRepeatsArePlayedAgain()
    {
        var staff = new Staff();
        var measure = staff.GetOrAddMeasure(1, TimeSignature.Common);
        var first = N(NoteName.C);
        first.IsTiedTo = true;
        measure.AddNote(first);
        measure.AddNote(N(NoteName.C));
        measure.EndBarline = BarlineType.RepeatEnd;

        Performance.Of(staff, PlaybackOrder.Of(staff.Measures)).Select(n => (n.Start, n.End))
            .Should().Equal((0, 2048), (4096, 4096 + 2048));
    }
}
