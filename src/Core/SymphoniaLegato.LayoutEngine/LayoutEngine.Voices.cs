// File: LayoutEngine.Voices.cs
// Description: Keeps two voices on one staff out of each other's way: noteheads side by side, rests above or below.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.LayoutEngine;

public sealed partial class LayoutEngine
{
    // In staff spaces.
    private const double WholeHeadWidth = 1.7;   // a whole note is wider than the others
    private const double StemClearance  = 0.3;   // where a stem would run through the other head

    // In staff positions (half spaces); 5 is the middle line.
    private const int UpperRest = 9, LowerRest = 1;
    private const int UpperWholeRest = 7;        // hangs one line higher than the others stand
    private const int RestClearance  = 4;        // between the middle of a rest and a notehead
    private const int LongRestClearance = 3;     // the same for the bar of a half or whole rest
    private const int AccidentalReach = 6;       // closer accidentals would touch

    /// <summary>How a note makes room for the other voice.</summary>
    /// <param name="Tick">Its beat.</param>
    /// <param name="Head">How far the head of voice 2 moves right on this beat, in staff spaces.</param>
    /// <param name="Accidental">How much further left the accidental of voice 2 goes.</param>
    /// <param name="RestPosition">Staff position, if it is a rest.</param>
    private sealed record VoicePlace(int Tick, double Head, double Accidental, int RestPosition);

    private static Dictionary<Guid, VoicePlace> VoicePlaces(Measure measure, Clef clef) =>
        measure.Notes.ToDictionary(n => n.Id, note =>
        {
            if (note.IsRest) return new VoicePlace(note.TickOffset, 0, 0, RestPosition(measure, note, clef));
            var other = measure.Notes.Find(n => n.Voice != note.Voice && n.TickOffset == note.TickOffset && !n.IsRest);
            if (other is null) return new VoicePlace(note.TickOffset, 0, 0, 0);
            var (upper, lower) = note.Voice == 1 ? (note, other) : (other, note);
            return new VoicePlace(note.TickOffset, HeadShift(upper, lower, clef),
                AccidentalsTouch(upper, lower, clef) ? AccidentalWidth : 0, 0);
        });

    private static List<int> Positions(Note note, Clef clef) =>
        note.ChordNotes.Prepend(note.Pitch!.Value).Select(p => PitchToStaffPosition(p, clef)).ToList();

    private static double HeadShift(Note upper, Note lower, Clef clef)
    {
        int bottom = Positions(upper, clef).Min(), top = Positions(lower, clef).Max();
        if (bottom - top >= 2) return 0; // clear of each other
        if (bottom == top && CanShareHead(upper, lower)) return 0;
        double width = upper.Duration.Value >= NoteValue.Whole || lower.Duration.Value >= NoteValue.Whole
            ? WholeHeadWidth : 2 * NoteHeadRx;
        return width + (bottom < top ? StemClearance : 0); // the voices cross
    }

    /// <summary>The same pitch in both voices is one notehead with two stems, if both notes
    /// have the same kind of head.</summary>
    private static bool CanShareHead(Note upper, Note lower)
    {
        static NoteValue Kind(Note n) => n.Duration.Value < NoteValue.Half ? NoteValue.Quarter : n.Duration.Value;
        var pitches = lower.ChordNotes.Append(lower.Pitch!.Value);
        return Kind(upper) == Kind(lower) && upper.Duration.Value < NoteValue.Whole && upper.Duration.Dots == lower.Duration.Dots
            && upper.ChordNotes.Append(upper.Pitch!.Value).Any(pitches.Contains);
    }

    private static bool AccidentalsTouch(Note upper, Note lower, Clef clef)
    {
        List<int> Shown(Note note) => Positions(note, clef)
            .Zip(note.ChordShowAccidentals.Prepend(note.ShowAccidental)).Where(p => p.Second).Select(p => p.First).ToList();
        return Shown(upper).Any(a => Shown(lower).Any(b => Math.Abs(a - b) < AccidentalReach));
    }

    /// <summary>Rests of voice 1 go up and those of voice 2 down, further if the other voice's
    /// notes are in the way. Always on a line.</summary>
    private static int RestPosition(Measure measure, Note rest, Clef clef)
    {
        bool upper = rest.Voice == 1;
        int usual = !upper ? LowerRest : rest.Duration.Value >= NoteValue.Whole ? UpperWholeRest : UpperRest;
        int clearance = rest.Duration.Value >= NoteValue.Half ? LongRestClearance : RestClearance;
        int end = rest.TickOffset + rest.Duration.Ticks;
        var meanwhile = measure.Notes.Where(n => n.Voice != rest.Voice && !n.IsRest
            && n.TickOffset < end && n.TickOffset + n.Duration.Ticks > rest.TickOffset).SelectMany(n => Positions(n, clef)).ToList();
        if (meanwhile.Count == 0) return usual;
        int clear = upper ? meanwhile.Max() + clearance : meanwhile.Min() - clearance;
        if (clear % 2 == 0) clear += upper ? 1 : -1;
        return upper ? Math.Max(usual, clear) : Math.Min(usual, clear);
    }
}
