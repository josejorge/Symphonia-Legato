// File: AccidentalProcessor.cs
// Description: Determines which notes need a visible accidental, given the key signature and preceding accidentals in the measure.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 1.1.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.NotationEngine;

/// <summary>
/// Determines which notes need explicit accidental symbols rendered,
/// taking the key signature and preceding accidentals in the measure into account.
/// </summary>
public static class AccidentalProcessor
{
    /// <summary>
    /// An accidental is shown whenever a pitch differs from what a reader would expect:
    /// the last accidental at the same letter and octave in this measure, or failing
    /// that the key signature. Chord pitches follow exactly the same rule.
    /// </summary>
    public static void Process(Measure measure, KeySignature keySig)
    {
        var altered = keySig.AlteredNotes.ToHashSet();
        var keyAccidental = keySig.Fifths > 0 ? Accidental.Sharp : Accidental.Flat;

        // What has been written so far in this measure (cleared at the bar line).
        var written = new Dictionary<(NoteName, int), Accidental>();

        bool NeedsAccidental(Pitch pitch)
        {
            var slot = (pitch.Name, pitch.Octave);
            var expected = written.TryGetValue(slot, out var seen) ? seen
                : altered.Contains(pitch.Name.ToString()) ? keyAccidental
                : Accidental.Natural;
            written[slot] = pitch.Accidental;
            return pitch.Accidental != expected;
        }

        foreach (var note in measure.Notes.OrderBy(n => n.TickOffset))
        {
            note.ShowAccidental = false;
            note.ChordShowAccidentals.Clear();
            if (note.Pitch is not { } pitch) continue;

            // A note held over from the previous one by a tie is not re-spelled.
            note.ShowAccidental = NeedsAccidental(pitch) && !note.IsTiedFrom;
            foreach (var chordPitch in note.ChordNotes)
                note.ChordShowAccidentals.Add(NeedsAccidental(chordPitch) && !note.IsTiedFrom);
        }
    }
}
