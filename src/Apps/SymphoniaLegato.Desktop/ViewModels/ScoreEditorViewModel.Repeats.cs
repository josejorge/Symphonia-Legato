// File: ScoreEditorViewModel.Repeats.cs
// Description: The part of the score editor that adds repeat signs, endings and other bar lines.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using CommunityToolkit.Mvvm.Input;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Desktop.ViewModels;

public sealed partial class ScoreEditorViewModel
{
    /// <summary>The measures the selected notes span, or just the current one.</summary>
    private (Measure First, Measure Last)? ChosenMeasures()
    {
        if (CurrentStaff is not { } staff || staff.GetMeasure(SelectedMeasure) is not { } current) return null;
        var chosen = staff.Measures.Where(m => m.Notes.Any(n => SelectedNoteIds.Contains(n.Id))).OrderBy(m => m.Number).ToList();
        return chosen.Count > 1 ? (chosen[0], chosen[^1]) : (current, current);
    }

    /// <summary>Puts a start-repeat sign before the chosen measures, or takes it away.</summary>
    [RelayCommand]
    private void ToggleRepeatStart()
    {
        if (ChosenMeasures() is not var (first, _)) return;
        bool on = first.StartBarline != BarlineType.RepeatStart;
        Editor!.SetStartBarline(first.Number, on ? BarlineType.RepeatStart : BarlineType.Single);
        Report(on ? $"The repeat starts at measure {first.Number}" : "Repeat sign removed");
    }

    /// <summary>Puts an end-repeat sign after the chosen measures, or takes it away.</summary>
    [RelayCommand]
    private void ToggleRepeatEnd()
    {
        if (ChosenMeasures() is not var (_, last)) return;
        bool on = last.EndBarline != BarlineType.RepeatEnd;
        Editor!.SetEndBarline(last.Number, on ? BarlineType.RepeatEnd : BarlineType.Single);
        Report(on ? $"The repeat ends after measure {last.Number}" : "Repeat sign removed");
    }

    /// <summary>Marks the chosen measures as the first or second ending, or removes that.
    /// A first ending needs a repeat sign to mean anything, so it brings one along.</summary>
    [RelayCommand]
    private void ToggleEnding(string numberText)
    {
        if (!int.TryParse(numberText, out int number) || ChosenMeasures() is not var (first, last)) return;
        bool on = !(first.Endings.Contains(number) && last.Endings.Contains(number));
        Editor!.SetEnding(first.Number, last.Number, on ? [number] : [], closeWithRepeat: on && number == 1);
        string where = first == last ? $"Measure {first.Number}" : $"Measures {first.Number} to {last.Number}";
        Report(on ? $"{where}: played only the {(number == 1 ? "first" : "second")} time" : "Ending removed");
    }

    /// <summary>Changes the bar line after the chosen measures.</summary>
    [RelayCommand]
    private void SetBarline(BarlineType type)
    {
        if (ChosenMeasures() is not var (_, last)) return;
        Editor!.SetEndBarline(last.Number, type);
        Report($"Bar line changed after measure {last.Number}");
    }
}
