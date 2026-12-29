// File: StaffPositionCalculator.cs
// Description: Converts between staff position and pitch; must stay the exact inverse of itself (round-trip tested).
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.1.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.NotationEngine;

/// <summary>
/// Converts between MIDI pitch numbers and staff line/space positions.
/// Position 0 = first ledger line below the staff.
/// Position 1 = bottom line of the staff.
/// Positions increase upward (2=space, 3=2nd line, etc.)
/// </summary>
public static class StaffPositionCalculator
{
    // Diatonic steps from C (C=0, D=1, E=2, F=3, G=4, A=5, B=6)
    private static readonly int[] DiatonicStep = { 0, 0, 1, 1, 2, 3, 3, 4, 4, 5, 5, 6 };

    /// <summary>
    /// Returns the staff position (half-steps from the bottom staff line).
    /// Positive = above bottom line, negative = below.
    /// </summary>
    public static int Calculate(Pitch pitch, Clef clef)
    {
        // Use the written letter and octave, never the sounding semitone: B-flat is
        // drawn on the B line, not on A (its MIDI number alone would say A-sharp).
        int diatonicNote = (pitch.Octave + 1) * 7 + (int)pitch.Name;
        int refMidi = clef.BottomLineMidi;
        int diatonicRef  = DiatonicStep[refMidi % 12] + (refMidi / 12) * 7;

        // +1 because position 1 = bottom line (ref note), 0 = space below it
        return diatonicNote - diatonicRef + 1;
    }

    /// <summary>Returns how many ledger lines are needed and whether they're above or below.</summary>
    public static (int count, bool above) GetLedgerLines(int staffPosition)
    {
        // Staff occupies positions 1–9 (5 lines, 4 spaces)
        if (staffPosition <= 0)
            return ((Math.Abs(staffPosition) + 1) / 2, false);
        if (staffPosition > 9)
            return ((staffPosition - 9) / 2, true); // 10 = the space touching the top line
        return (0, false);
    }

    /// <summary>Reconstructs the nearest pitch matching a staff position + key signature.</summary>
    public static Pitch FromStaffPosition(int staffPosition, Clef clef, KeySignature key)
    {
        int refMidi = clef.BottomLineMidi;
        int refDiatonic = DiatonicStep[refMidi % 12] + (refMidi / 12) * 7;

        // Exact inverse of Calculate: pos = diatonicNote - diatonicRef + 1, and a
        // diatonic value D decomposes as D = (int)name + (octave + 1) * 7.
        // (The previous version dropped the -1 and the octave shift, so it returned
        // a pitch a step and an octave too high — click-entered notes played wrong.)
        int targetDiatonic = refDiatonic + staffPosition - 1;
        int step   = ((targetDiatonic % 7) + 7) % 7;   // 0 = C … 6 = B
        int octave = (targetDiatonic - step) / 7 - 1;   // diatonic group → real octave

        NoteName name = (NoteName)step;

        // Apply key signature accidentals
        Accidental acc = Accidental.Natural;
        if (key.Fifths > 0 && key.AlteredNotes.Contains(name.ToString()))
            acc = Accidental.Sharp;
        else if (key.Fifths < 0 && key.AlteredNotes.Contains(name.ToString()))
            acc = Accidental.Flat;

        return new Pitch(name, acc, octave);
    }
}
