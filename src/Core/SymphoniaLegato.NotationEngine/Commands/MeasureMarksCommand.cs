// File: MeasureMarksCommand.cs
// Description: Undoable change to the bar lines, repeat signs and endings of one or more measures, on every staff.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.NotationEngine;

/// <summary>Bar lines and endings belong to the whole system, so every staff changes alike.</summary>
internal sealed class MeasureMarksCommand(string description, int first, int last, Action<Measure> change) : IScoreCommand
{
    private readonly List<(Measure Measure, BarlineType Start, BarlineType End, IReadOnlyList<int> Endings)> _before = [];

    public string Description => description;

    public void Execute(Score score)
    {
        _before.Clear();
        foreach (var m in score.Parts.SelectMany(p => p.Staves).SelectMany(s => s.Measures)
                     .Where(m => m.Number >= first && m.Number <= last))
        {
            _before.Add((m, m.StartBarline, m.EndBarline, m.Endings));
            change(m);
        }
    }

    public void Undo(Score score)
    {
        foreach (var (m, start, end, endings) in _before)
            (m.StartBarline, m.EndBarline, m.Endings) = (start, end, endings);
    }
}
