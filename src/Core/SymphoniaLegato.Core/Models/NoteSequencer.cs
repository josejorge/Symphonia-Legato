// File: NoteSequencer.cs
// Description: Places imported notes, which may have gaps or any length, into a measure of back-to-back standard note values. Shared by the MusicXML and MIDI importers.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.1.0

namespace SymphoniaLegato.Core.Models;

/// <summary>
/// The editor stores a measure as notes and rests that follow each other without gaps.
/// Imported or pasted music is timed freely, so silence becomes rests and a length that no single
/// note value can express becomes several tied notes.
/// </summary>
public static class NoteSequencer
{
    private const int MaxDots = 2;

    // Longest first, so greedy decomposition uses as few notes as possible.
    private static readonly Duration[] Candidates = Enum.GetValues<NoteValue>()
        .SelectMany(v => Enumerable.Range(0, MaxDots + 1).Select(dots => new Duration(v, dots)))
        .Where(d => (int)d.Value >> d.Dots >= (int)NoteValue.OneTwentyEighth)
        .OrderByDescending(d => d.Ticks).ToArray();

    /// <summary>Splits a tick length into standard durations. A remainder shorter than a
    /// 128th note is dropped.</summary>
    public static List<Duration> Decompose(int ticks)
    {
        var result = new List<Duration>();
        while (ticks >= (int)NoteValue.OneTwentyEighth)
        {
            var best = Candidates.First(d => d.Ticks <= ticks);
            result.Add(best);
            ticks -= best.Ticks;
        }
        return result;
    }

    /// <summary>Adds rests until a voice is filled up to <paramref name="tick"/>.</summary>
    public static void PadTo(Measure measure, int tick, int voice = 1)
    {
        foreach (var duration in Decompose(tick - measure.UsedIn(voice)))
            measure.AddNote(new Note { Voice = voice, Duration = duration });
    }

    /// <summary>The same sound again, to be tied to from <paramref name="note"/>. Articulation,
    /// fingering and lyrics belong to the first piece only.</summary>
    public static Note Continuation(Note note)
    {
        var next = new Note { Voice = note.Voice, Pitch = note.Pitch, Duration = note.Duration, Velocity = note.Velocity, Hand = note.Hand };
        next.ChordNotes.AddRange(note.ChordNotes);
        return next;
    }

    /// <summary>Adds a note sounding from start to end (ticks inside the measure). The given
    /// object becomes the first piece, so references to it stay valid.</summary>
    /// <returns>The last tied piece, or null if the length is too short to write.</returns>
    public static Note? Place(Measure measure, Note note, int start, int end)
    {
        PadTo(measure, start, note.Voice);
        var pieces = Decompose(end - Math.Max(start, measure.UsedIn(note.Voice)));
        if (pieces.Count == 0) return null;

        bool tiedOnwards = note.IsTiedTo;
        var last = note;
        for (int i = 0; i < pieces.Count; i++)
        {
            var piece = i == 0 ? note : Continuation(note);
            piece.Duration = pieces[i];
            piece.IsTiedTo = i < pieces.Count - 1 ? !note.IsRest : tiedOnwards;
            measure.AddNote(piece);
            last = piece;
        }
        return last;
    }
}
