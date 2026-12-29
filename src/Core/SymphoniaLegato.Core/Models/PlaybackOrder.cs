// File: PlaybackOrder.cs
// Description: Works out the order in which measures are played, following repeat signs and first/second endings.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

namespace SymphoniaLegato.Core.Models;

/// <summary>A run of measures to play over and over, by their numbers on the sheet.</summary>
public readonly record struct LoopRange(int First, int Last);

/// <summary>
/// The measures in playing order. With repeats, one written measure is played several times,
/// so time in the performance and position on the paper differ; this converts between them.
/// All positions are in ticks from the start.
/// </summary>
public sealed class PlaybackOrder
{
    /// <summary>One measure being played once. "IsJump": it does not follow the measure
    /// played just before it.</summary>
    public sealed record Step(int MeasureNumber, TimeSignature Meter, int WrittenStart, int PlayedStart, bool IsJump)
    {
        public int Length => Math.Max(1, Meter.TicksPerMeasure);
    }

    /// <summary>A damaged file must not make the piece endless.</summary>
    private const int MaxSteps = 20_000;

    public IReadOnlyList<Step> Steps { get; }

    private PlaybackOrder(List<Step> steps) => Steps = steps;

    /// <summary>Repeat signs are the same on every staff, so the first one decides.</summary>
    public static PlaybackOrder Of(Score score) =>
        Of(score.Parts.SelectMany(p => p.Staves).FirstOrDefault()?.Measures ?? []);

    public static PlaybackOrder Of(IEnumerable<Measure> source)
    {
        var measures = source.OrderBy(m => m.Number).ToList();
        var written = new int[measures.Count + 1];
        for (int i = 0; i < measures.Count; i++)
            written[i + 1] = written[i] + Math.Max(1, measures[i].TimeSignature.TicksPerMeasure);

        var steps = new List<Step>();
        int played = 0, previous = -1;
        int section = 0, pass = 1; // where "go back" leads, and which time through this is
        for (int i = 0; i < measures.Count && steps.Count < MaxSteps;)
        {
            var m = measures[i];
            // A start sign, or the first measure after a group of endings, opens a new section.
            bool afterEndings = i > 0 && m.Endings.Count == 0 && measures[i - 1].Endings.Count > 0;
            if (i != section && (m.StartBarline == BarlineType.RepeatStart || afterEndings))
                (section, pass) = (i, 1);

            if (m.Endings.Count > 0 && !m.Endings.Contains(pass)) { i++; continue; } // another time's ending

            steps.Add(new Step(m.Number, m.TimeSignature, written[i], played, previous != i - 1));
            played += steps[^1].Length;
            previous = i;

            if (m.EndBarline == BarlineType.RepeatEnd)
            {
                if (pass < Times(measures, i)) { pass++; i = section; continue; }
                (section, pass) = (i + 1, 1);
            }
            i++;
        }
        return new PlaybackOrder(steps);
    }

    /// <summary>How many times the section ending at this repeat sign is played.</summary>
    private static int Times(List<Measure> measures, int index)
    {
        if (measures[index].Endings.Count == 0) return Math.Max(2, measures[index].RepeatCount);
        // With endings, once for every number in the group of brackets.
        int first = index, last = index;
        while (first > 0 && measures[first - 1].Endings.Count > 0) first--;
        while (last + 1 < measures.Count && measures[last + 1].Endings.Count > 0) last++;
        var group = measures.GetRange(first, last - first + 1);
        int highest = group.Max(m => m.Endings.Max());
        // A lone first ending: the next time through skips it and simply carries on.
        bool alone = group.All(m => m.Endings.SequenceEqual(group[0].Endings));
        return alone ? highest + 1 : highest;
    }

    /// <summary>Written position of a moment in the performance; the end if it is over.</summary>
    public double ToWritten(double playedTick)
    {
        if (StepAt(playedTick) is not { } step) return playedTick;
        return step.WrittenStart + (playedTick - step.PlayedStart);
    }

    /// <summary>When a written position is first reached.</summary>
    public double ToPlayed(double writtenTick)
    {
        var step = Steps.FirstOrDefault(s => writtenTick >= s.WrittenStart && writtenTick < s.WrittenStart + s.Length);
        return step is null ? writtenTick : step.PlayedStart + (writtenTick - step.WrittenStart);
    }

    /// <summary>When a run of measures is played, from the first time its first measure comes to
    /// the last time its last one does without leaving the run, so repeats inside it are kept.
    /// Null if the first measure is never played.</summary>
    public (int Start, int End)? Section(LoopRange range)
    {
        int first = Steps.ToList().FindIndex(s => s.MeasureNumber == range.First);
        if (first < 0) return null;
        int last = first;
        bool reached = false; // until then a repeat may lead back out of the run
        for (int i = first; i < Steps.Count; i++)
        {
            int number = Steps[i].MeasureNumber;
            if (number == range.Last) (last, reached) = (i, true);
            else if (reached && (number < range.First || number > range.Last)) break;
        }
        return (Steps[first].PlayedStart, Steps[last].PlayedStart + Steps[last].Length);
    }

    /// <summary>The measure being played at a moment, or null past the end.</summary>
    public Step? StepAt(double playedTick) =>
        Steps.FirstOrDefault(s => playedTick < s.PlayedStart + s.Length);
}
