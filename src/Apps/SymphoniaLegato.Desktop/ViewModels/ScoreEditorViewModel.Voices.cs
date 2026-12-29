// File: ScoreEditorViewModel.Voices.cs
// Description: The palette's voice buttons: choosing the voice for new notes, and moving selected notes to the other voice.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Desktop.ViewModels;

public sealed partial class ScoreEditorViewModel
{
    /// <summary>The voice that notes are entered in and that the arrow keys walk through.
    /// Always the selected note's voice.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVoice1), nameof(IsVoice2))]
    private int _activeVoice = 1;

    public bool IsVoice1 => ActiveVoice == 1;
    public bool IsVoice2 => ActiveVoice == 2;

    /// <summary>While entering notes: goes on in this voice, after what it already holds in the
    /// current measure. In selection mode: moves the selected notes to it.</summary>
    [RelayCommand]
    private void SelectVoice(string number)
    {
        int voice = Math.Clamp(int.Parse(number, CultureInfo.InvariantCulture), 1, Measure.MaxVoices);
        if (voice == ActiveVoice || Editor is null || CurrentStaff is not { } staff) return;
        if (!InputMode && SelectedNoteId is not null)
        {
            MoveSelectionToVoice(staff, voice);
            return;
        }
        ActiveVoice = voice;
        SetSelection(staff.Id, SelectedMeasure, null);
        DisarmPlayback();
        bool empty = staff.GetMeasure(SelectedMeasure)?.In(voice).Count is null or 0;
        Report(empty ? $"Voice {voice} starts at the beginning of measure {SelectedMeasure}. To start later, enter rests or click under a later note"
            : $"Voice {voice} goes on in measure {SelectedMeasure}");
    }

    private void MoveSelectionToVoice(Staff staff, int voice)
    {
        var (moved, replaced) = Editor!.MoveToVoice(staff.Id, SelectedNoteIds, voice);
        if (moved.Count == 0)
        {
            Report($"Cannot move these notes: that would cut a tuplet of voice {voice} in two");
            return;
        }
        ActiveVoice = voice;
        var notes = InOrder(staff);
        SelectRun(staff, notes, notes.FindIndex(n => n.Note.Id == moved[0]), notes.FindIndex(n => n.Note.Id == moved[^1]));
        DisarmPlayback();
        Report($"Moved to voice {voice}" + ReplacedText(replaced));
    }
}
