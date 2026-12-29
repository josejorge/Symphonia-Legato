// File: RewriteMeasuresCommand.cs
// Description: Undoable command that swaps the contents of several measures of one staff at once.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.NotationEngine;

/// <summary>
/// Replaces what the given measures hold, adding measures at the end when a number does not
/// exist yet. Because it keeps the old contents whole, an edit touching many notes is undone
/// in one step. Changed notes must be copies, never the original objects altered in place,
/// or there would be nothing to go back to.
/// </summary>
internal sealed class RewriteMeasuresCommand(Guid staffId, string description,
    IReadOnlyDictionary<int, List<Note>> contents, IReadOnlyList<Slur>? slurs = null) : IScoreCommand
{
    private readonly Dictionary<int, List<Note>> _before = [];
    private AddMeasuresCommand? _added;

    public string Description => description;

    public void Execute(Score score)
    {
        int missing = contents.Keys.DefaultIfEmpty(0).Max() - score.TotalMeasures;
        _added = missing > 0 ? new AddMeasuresCommand(score.TotalMeasures, missing) : null;
        _added?.Execute(score);

        _before.Clear();
        foreach (var (number, notes) in contents)
        {
            if (Find(score, number) is not { } measure) continue;
            _before[number] = [.. measure.Notes];
            Fill(measure, notes);
        }
        foreach (var slur in slurs ?? []) Find(score, slur.StartMeasure)?.Slurs.Add(slur);
    }

    public void Undo(Score score)
    {
        foreach (var slur in slurs ?? []) Find(score, slur.StartMeasure)?.Slurs.RemoveAll(s => s.Id == slur.Id);
        foreach (var (number, notes) in _before)
            if (Find(score, number) is { } measure) Fill(measure, notes);
        _added?.Undo(score);
    }

    private static void Fill(Measure measure, IEnumerable<Note> notes)
    {
        measure.Notes.Clear();
        measure.Notes.AddRange(notes);
        measure.RecalculateOffsets();
    }

    private Measure? Find(Score score, int number) =>
        score.Parts.SelectMany(p => p.Staves).FirstOrDefault(s => s.Id == staffId)?.GetMeasure(number);
}
