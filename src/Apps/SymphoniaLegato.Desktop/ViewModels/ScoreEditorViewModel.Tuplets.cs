// File: ScoreEditorViewModel.Tuplets.cs
// Description: The palette's triplet button and tuplet menu, and entering notes into a tuplet.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Desktop.ViewModels;

public sealed partial class ScoreEditorViewModel
{
    /// <summary>Notes per tuplet, 0 = none. While entering notes: what the next note starts.
    /// In selection mode: what the selected note belongs to.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTriplet), nameof(IsOtherTuplet))]
    private int _activeTuplet;

    public bool IsTriplet => ActiveTuplet == TupletRatio.Triplet.Actual;
    public bool IsOtherTuplet => ActiveTuplet > 0 && !IsTriplet;

    private static string TupletName(int notes) => notes switch
    {
        2 => "duplet", 3 => "triplet", 4 => "quadruplet", 5 => "quintuplet", 6 => "sextuplet", 7 => "septuplet", _ => "tuplet"
    };

    /// <summary>While entering notes: arms tuplets of this many notes, or disarms them. In
    /// selection mode: divides the selected note into one, or turns its tuplet back into a note.</summary>
    [RelayCommand]
    private void ToggleTuplet(string notes)
    {
        int count = int.Parse(notes, CultureInfo.InvariantCulture);
        string name = TupletName(count);
        if (InputMode)
        {
            ActiveTuplet = ActiveTuplet == count ? 0 : count;
            Report(ActiveTuplet == 0 ? $"No more {name}s after this one"
                : $"The next notes are {name}s: choose their length and enter {count} notes");
            return;
        }
        if (Editor is null || FindSelected() is not { } sel) { Report("Select a note first"); return; }
        if (SelectedNoteIds.Count > 1) { Report($"Select a single note to make a {name}"); return; }

        if (sel.Note.TupletGroup is not null)
        {
            if (sel.Note.Duration.Tuplet.Actual != count)
            {
                Report($"This note is already in a {TupletName(sel.Note.Duration.Tuplet.Actual)} — remove that first");
                return;
            }
            var staff = CurrentStaff!;
            int index = sel.Measure.Notes.IndexOf(sel.Measure.TupletOf(sel.Note.TupletGroup.Value)[0]);
            int removed = Editor.RemoveTuplet(staff.Id, sel.Measure.Number, sel.Note.Id);
            SetSelection(staff.Id, sel.Measure.Number, sel.Measure.Notes[index].Id);
            Report($"The {name} is one note again" + ReplacedText(removed));
        }
        else if (Editor.MakeTuplet(SelectedStaffId, sel.Measure.Number, sel.Note.Id, TupletRatio.For(count)))
            Report($"Made a {name} — press N and enter its other notes in place of the rests");
        else
            Report(count is 2 or 4 ? $"Only a dotted note can become a {name}" : $"A note of this length cannot become a {name}");
        DisarmPlayback();
        ShowSelectedLength();
    }

    /// <summary>The place in a tuplet that a note entered at this index takes, or null when it
    /// goes between notes as usual. Nothing can be squeezed into a tuplet, only replaced.</summary>
    private Note? TupletPlace(Measure measure, int index)
    {
        var line = measure.In(ActiveVoice);
        if (index < 0 || index >= line.Count || line[index] is not { TupletGroup: { } group } next) return null;
        return next.IsRest || (index > 0 && line[index - 1].TupletGroup == group) ? next : null;
    }

    private bool WriteInTuplet(Staff staff, Measure measure, Note place, Note note)
    {
        if (Editor!.SetInTuplet(staff.Id, measure.Number, place.Id, note) is not { } replaced)
        {
            Report($"Too long for what is left of the {TupletName(place.Duration.Tuplet.Actual)}");
            return false;
        }
        if (!place.IsRest) replaced++; // the note that stood here
        if (replaced > 0) Report("Written" + ReplacedText(replaced));
        return true;
    }
}
