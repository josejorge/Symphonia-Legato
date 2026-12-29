// File: ScoreEditorViewModel.NoteCard.cs
// Description: The card of tools that appears beside a clicked note, and the marks offered in the pen tray's drawers.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.Desktop.ViewModels;

public sealed partial class ScoreEditorViewModel
{
    private MarksViewModel? _marks;
    /// <summary>What the drawers offer.</summary>
    public MarksViewModel Marks => _marks ??= new MarksViewModel(this);

    /// <summary>The note that was clicked. The card is gone as soon as another one is selected.</summary>
    private Guid? _cardNote;

    public bool ShowNoteCard => _cardNote is { } id && id == SelectedNoteId && SelectedNoteIds.Count <= 1
        && !EnteringSlur && FindSelected()?.Note.IsRest == false;

    /// <summary>The selected note's mark, so the card can light its button.</summary>
    public Articulation SelectedArticulation => FindSelected()?.Note.Articulation ?? Articulation.None;

    /// <summary>Opens the card at the selected note.</summary>
    public void OpenNoteCard()
    {
        _cardNote = SelectedNoteId;
        OnPropertyChanged(nameof(ShowNoteCard));
    }

    /// <summary>Returns false if it was not open.</summary>
    public bool CloseNoteCard()
    {
        if (!ShowNoteCard) return false;
        _cardNote = null;
        OnPropertyChanged(nameof(ShowNoteCard));
        return true;
    }

    [RelayCommand]
    private void SetSelectedAccidental(Accidental accidental) => ChangeAccidental(accidental);

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(SelectedNoteId) or nameof(SelectedNoteIds) or nameof(EnteringSlur) or nameof(LayoutResult))
        {
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(ShowNoteCard)));
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(SelectedArticulation)));
        }
    }
}
