// File: Performance.cs
// Description: Every note of a score as it is performed: repeats followed and ties joined, with the hand and finger that play it.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

namespace SymphoniaLegato.Core.Models;

/// <summary>One key press. Times are in ticks from the start of the performance.</summary>
/// <param name="Midi">Key number; 60 is middle C.</param>
/// <param name="Start">When the key goes down.</param>
/// <param name="End">When it is released.</param>
/// <param name="Hand">Never <see cref="Models.Hand.Unassigned"/>.</param>
/// <param name="Finger">1 to 5, or 0 if the score does not say.</param>
/// <param name="Velocity">How hard, 0 to 127.</param>
public sealed record PerformedNote(int Midi, int Start, int End, Hand Hand, int Finger, int Velocity);

/// <summary>Works out what is played and when. The MIDI file and the learning mode both use
/// this, so the keys that light up are the ones that are heard.</summary>
public static class Performance
{
    /// <summary>Every note of the score, in playing order.</summary>
    public static List<PerformedNote> Of(Score score, PlaybackOrder order) =>
        score.Parts.SelectMany(p => p.Staves.SelectMany((staff, i) => Of(staff, order, HandOf(p, i))))
            .OrderBy(n => n.Start).ThenBy(n => n.Midi).ToList();

    /// <summary>On a piano the upper staff is for the right hand and the lower for the left.</summary>
    private static Hand HandOf(Part part, int staffIndex) =>
        part.Staves.Count > 1 && staffIndex > 0 ? Hand.Left : Hand.Right;

    /// <summary>The notes of one staff. A note marked with a hand keeps it; the others get
    /// <paramref name="usualHand"/>.</summary>
    public static List<PerformedNote> Of(Staff staff, PlaybackOrder order, Hand usualHand = Hand.Right) =>
        staff.Measures.Any(m => m.HasTwoVoices)
            ? OnOneKeyboard(Enumerable.Range(1, Measure.MaxVoices).SelectMany(voice => Of(staff, voice, order, usualHand)))
            : Of(staff, 1, order, usualHand);

    /// <summary>Two voices can want the same key at once, but a piano has only one: pressed
    /// together it is one note, as long as the longer of the two; pressed again while it is
    /// held, it is struck again and still held to the end of the longer.</summary>
    private static List<PerformedNote> OnOneKeyboard(IEnumerable<PerformedNote> notes)
    {
        var result = new List<PerformedNote>();
        foreach (var key in notes.GroupBy(n => n.Midi))
        {
            PerformedNote? held = null;
            foreach (var note in key.OrderBy(n => n.Start))
            {
                var next = note;
                if (held is not null && note.Start < held.End)
                {
                    next = note with { End = Math.Max(note.End, held.End), Velocity = Math.Max(note.Velocity, held.Velocity) };
                    if (note.Start == held.Start) next = next with { Finger = Math.Max(note.Finger, held.Finger) };
                    else result.Add(held with { End = note.Start });
                }
                else if (held is not null) result.Add(held);
                held = next;
            }
            if (held is not null) result.Add(held);
        }
        return result.OrderBy(n => n.Start).ThenBy(n => n.Midi).ToList();
    }

    private static List<PerformedNote> Of(Staff staff, int voice, PlaybackOrder order, Hand usualHand)
    {
        var result = new List<PerformedNote>();
        // Notes still sounding, by key. A tied note prolongs its entry instead of starting a
        // new one, so the tie is one long note.
        var sounding = new Dictionary<int, PerformedNote>();
        void Release(Func<int, bool> which)
        {
            foreach (int midi in sounding.Keys.Where(which).ToList())
            {
                result.Add(sounding[midi]);
                sounding.Remove(midi);
            }
        }

        Note? previous = null;
        var measures = staff.Measures.GroupBy(m => m.Number).ToDictionary(g => g.Key, g => g.First());
        foreach (var step in order.Steps)
        {
            if (step.IsJump) previous = null; // a tie does not reach across a repeat
            if (!measures.TryGetValue(step.MeasureNumber, out var measure)) continue;
            foreach (var note in measure.In(voice))
            {
                bool tied = previous is { IsTiedTo: true, Pitch: { } before } && note.Pitch is { } now
                            && before.MidiNumber == now.MidiNumber;
                previous = note;
                var pitches = note.Pitch is { } root
                    ? note.ChordNotes.Prepend(root).Select(p => p.MidiNumber).Where(m => m is >= 0 and <= 127).ToHashSet() : [];
                Release(midi => !tied || !pitches.Contains(midi));

                int from = step.PlayedStart + note.TickOffset, to = from + note.Duration.Ticks;
                foreach (int midi in pitches)
                    sounding[midi] = sounding.TryGetValue(midi, out var held)
                        ? held with { End = to }
                        : new PerformedNote(midi, from, to, note.Hand == Hand.Unassigned ? usualHand : note.Hand,
                            midi == note.Pitch?.MidiNumber ? note.Fingering : 0, Math.Clamp(note.Velocity, 0, 127));
            }
        }
        Release(_ => true);
        return result;
    }
}
