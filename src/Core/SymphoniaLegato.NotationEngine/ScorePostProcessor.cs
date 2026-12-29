// File: ScorePostProcessor.cs
// Description: Re-derives everything that depends on a score's notes (staff positions, ties, beams, stems, accidentals) after an edit, undo, redo or load.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.NotationEngine;

/// <summary>
/// Single place where derived notation state is computed. Pitch, duration and order are
/// the source of truth; nothing here may be needed to reconstruct the music. Because it
/// always recomputes from scratch, edits, undo and file loading cannot drift apart.
/// </summary>
public static class ScorePostProcessor
{
    /// <summary>Vertical centre of the staff — where rests are placed.</summary>
    private const int RestPosition = 5;

    public static void Process(Score score)
    {
        foreach (var staff in score.Parts.SelectMany(p => p.Staves))
            ProcessStaff(staff, score.InitialKeySignature);
    }

    private static void ProcessStaff(Staff staff, KeySignature initialKey)
    {
        // Clef and key carry forward until changed, and start afresh on every staff.
        var key  = initialKey;
        var clef = staff.DefaultClef;
        var previous = new Note?[Measure.MaxVoices + 1]; // by voice: a tie stays in its voice

        foreach (var measure in staff.Measures.OrderBy(m => m.Number))
        {
            key  = measure.KeySignatureChange ?? key;
            clef = measure.ClefChange ?? clef;

            foreach (var note in measure.Notes.OrderBy(n => n.TickOffset))
            {
                note.StaffPosition = note.Pitch is { } pitch
                    ? StaffPositionCalculator.Calculate(pitch, clef)
                    : RestPosition;
                note.IsTiedFrom = previous[note.Voice] is { } before && TieIsValid(before, note);
                note.Stem = StemDirection.Auto; // recomputed below, never sticky
                previous[note.Voice] = note;
            }

            BeamCalculator.AssignBeams(measure);
            AccidentalProcessor.Process(measure, key);
            foreach (var note in measure.Notes.Where(n => n.BeamGroup == 0))
                note.Stem = measure.HasTwoVoices && !note.IsRest && note.Duration.Value < NoteValue.Whole
                    ? StemDirectionCalculator.ForVoice(note.Voice) : StemDirectionCalculator.Calculate(note);
        }
    }

    /// <summary>True when <paramref name="from"/> is marked tied and <paramref name="to"/>
    /// really repeats the same sound (enharmonic spellings count).</summary>
    public static bool TieIsValid(Note from, Note to) =>
        from.IsTiedTo && from.Pitch is { } a && to.Pitch is { } b && a.MidiNumber == b.MidiNumber;

    /// <summary>Clef in force at a measure, including one inherited from earlier measures.</summary>
    public static Clef ClefAt(Staff staff, int measureNumber) =>
        staff.Measures.Where(m => m.Number <= measureNumber && m.ClefChange.HasValue)
            .OrderBy(m => m.Number).LastOrDefault()?.ClefChange ?? staff.DefaultClef;

    /// <summary>Key in force at a measure, including one inherited from earlier measures.</summary>
    public static KeySignature KeyAt(Score score, Staff staff, int measureNumber) =>
        staff.Measures.Where(m => m.Number <= measureNumber && m.KeySignatureChange.HasValue)
            .OrderBy(m => m.Number).LastOrDefault()?.KeySignatureChange ?? score.InitialKeySignature;
}
