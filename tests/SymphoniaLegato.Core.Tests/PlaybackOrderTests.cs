// File: PlaybackOrderTests.cs
// Description: Tests the order in which measures are played with repeat signs and endings.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

using FluentAssertions;
using SymphoniaLegato.Core.Models;
using Xunit;

namespace SymphoniaLegato.Core.Tests;

public sealed class PlaybackOrderTests
{
    private const int Bar = 4096; // ticks in a 4/4 measure

    /// <summary>Builds measures from a sketch: "|:" and ":|" repeats, "[1]" an ending, "x3" times.</summary>
    private static PlaybackOrder Play(params string[] bars) => PlaybackOrder.Of(bars.Select((text, i) => new Measure
    {
        Number = i + 1, TimeSignature = TimeSignature.Common,
        StartBarline = text.Contains("|:") ? BarlineType.RepeatStart : BarlineType.Single,
        EndBarline = text.Contains(":|") ? BarlineType.RepeatEnd : BarlineType.Single,
        RepeatCount = text.Contains("x3") ? 3 : 1,
        Endings = text.Contains("[1,2]") ? [1, 2] : text.Contains("[1]") ? [1] : text.Contains("[2]") ? [2] : text.Contains("[3]") ? [3] : []
    }));

    [Theory]
    [InlineData("1 2 3", "", "", "")]
    [InlineData("1 2 1 2 3", "", ":|", "")]                         // no start sign: back to the beginning
    [InlineData("1 2 3 2 3 4", "", "|:", ":|", "")]
    [InlineData("1 1 1 2", ":| x3", "")]
    [InlineData("1 1 2 2", ":|", ":|")]                             // the second repeat starts after the first
    [InlineData("1 2 1 3 4", "", "[1] :|", "[2]", "")]
    [InlineData("1 2 3 1 4 5", "", "[1]", "[1] :|", "[2]", "")]     // a first ending of two measures
    [InlineData("1 2 1 2 1 3", "", "[1,2] :|", "[3]")]
    [InlineData("1 2 1 3", "", "[1] :|", "")]                       // no second ending written
    [InlineData("1 2 1 3 4 5 4 5", "", "[1] :|", "[2]", "", ":|")]  // after the endings a new section begins
    [InlineData("1 2 1 3", "", "[1] :|", "[2] :|")]                 // each ending is played once
    public void Measures_ArePlayedInTheOrderAPianistWould(string expected, params string[] bars)
    {
        string.Join(" ", Play(bars).Steps.Select(s => s.MeasureNumber)).Should().Be(expected);
    }

    [Fact]
    public void Time_ConvertsBetweenPaperAndPerformance()
    {
        var order = Play("", ":|", ""); // played 1 2 1 2 3

        order.ToWritten(2 * Bar + 10).Should().Be(10, "the third measure played is measure 1 again");
        order.ToWritten(4 * Bar + 10).Should().Be(2 * Bar + 10);
        order.ToPlayed(2 * Bar + 10).Should().Be(4 * Bar + 10);
        order.ToPlayed(Bar).Should().Be(Bar, "the first time it is reached");
        order.StepAt(5 * Bar).Should().BeNull();
        order.Steps.Select(s => s.IsJump).Should().Equal(false, false, true, false, false);
    }

    [Fact]
    public void AnEmptyScore_HasNothingToPlay() => PlaybackOrder.Of(new Score()).Steps.Should().BeEmpty();

    [Fact]
    public void ASection_IsWhenItsMeasuresArePlayed()
    {
        var order = Play("", "", "", "");
        order.Section(new LoopRange(2, 3)).Should().Be((Bar, 3 * Bar));
        order.Section(new LoopRange(9, 9)).Should().BeNull();
    }

    [Fact]
    public void ASection_KeepsTheRepeatsInsideIt_ButNotThoseThatLeadOut()
    {
        // 1 2 3 2 3 4
        var order = Play("", "|:", ":|", "");
        order.Section(new LoopRange(2, 3)).Should().Be((Bar, 5 * Bar));
        order.Section(new LoopRange(3, 3)).Should().Be((2 * Bar, 3 * Bar));
        order.Section(new LoopRange(3, 4)).Should().Be((2 * Bar, 6 * Bar), "the way from 3 to 4 goes back over the repeat");
    }
}
