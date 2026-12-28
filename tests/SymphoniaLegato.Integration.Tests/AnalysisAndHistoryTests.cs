// File: AnalysisAndHistoryTests.cs
// Description: Offline chord and fingering analysis over several measures, and restoring a score from its git history.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SymphoniaLegato.AIEngine;
using SymphoniaLegato.Core.Models;
using SymphoniaLegato.GitIntegration;
using Xunit;

namespace SymphoniaLegato.Integration.Tests;

public sealed class AnalysisAndHistoryTests
{
    private static Note Chord(params int[] midi)
    {
        var note = new Note { Pitch = Pitch.FromMidi(midi[0]), Duration = Duration.Quarter };
        note.ChordNotes.AddRange(midi.Skip(1).Select(m => Pitch.FromMidi(m)));
        return note;
    }

    [Fact]
    public void Chords_ReportTheRealBassNote()
    {
        var score = Score.CreatePianoScore("Chords");
        var staff = score.Parts[0].Staves[0];
        var m = staff.GetOrAddMeasure(1, TimeSignature.Common);
        m.AddNote(Chord(67, 71, 74)); // G major in root position: G is not the lowest pitch class
        m.AddNote(Chord(64, 67, 72)); // C major over E

        var chords = ChordDetector.DetectForStaff(score, staff.Id)[0].Chords;

        chords[0].Should().BeEquivalentTo(new { Root = "G", BassNote = (string?)null });
        chords[1].Should().BeEquivalentTo(new { Root = "C", BassNote = "E" });
    }

    [Fact]
    public void KeyChange_AppliesUntilTheNextOne()
    {
        var score = Score.CreatePianoScore("Keys");
        var staff = score.Parts[0].Staves[0];
        for (int n = 1; n <= 3; n++) staff.GetOrAddMeasure(n, TimeSignature.Common).AddNote(Chord(67, 71, 74));
        staff.Measures[1].KeySignatureChange = new KeySignature(1, Mode.Major);

        ChordDetector.DetectForStaff(score, staff.Id).Select(m => m.Chords[0].RomanNumeral).Should().Equal("V", "I", "I");
    }

    [Fact]
    public void Fingering_FollowsTheMusic_NotTheTickInsideEachBar()
    {
        var score = Score.CreatePianoScore("Fingers");
        var staff = score.Parts[0].Staves[0];
        var notes = new[] { 60, 62, 64, 65, 67 }.Select(m => Chord(m)).ToList();
        for (int i = 0; i < notes.Count; i++) staff.GetOrAddMeasure(1 + i / 2, TimeSignature.Common).AddNote(notes[i]);

        var result = FingeringAdvisor.SuggestForStaff(score, staff.Id).Notes;

        result.Select(n => n.NoteId).Should().Equal(notes.Select(n => n.Id));
        result.Select(n => (int)n.Finger).Should().Equal(1, 2, 3, 4, 5);
    }

    [Fact]
    public void RestoringAVersion_ChangesOnlyThatFile_AndStaysOnTheBranch()
    {
        string dir = Directory.CreateTempSubdirectory("symphonia-git").FullName;
        try
        {
            string file = Path.Combine(dir, "a.enscore"), other = Path.Combine(dir, "other.txt");
            using var git = new ScoreVersionControl(NullLogger<ScoreVersionControl>.Instance);
            git.Open(dir);
            File.WriteAllText(file, "one");
            git.Commit("first");
            File.WriteAllText(file, "two");
            File.WriteAllText(other, "keep");
            git.Commit("second");

            git.RestoreFile(git.GetHistory()[^1].Sha, file);

            File.ReadAllText(file).Should().Be("one");
            File.ReadAllText(other).Should().Be("keep");
            git.GetHistory().Should().HaveCount(2, "history must still be reachable: no detached HEAD");
            git.HasChanges(file).Should().BeTrue();
        }
        finally
        {
            // git marks its object files read-only, which blocks a plain recursive delete.
            foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(dir, recursive: true);
        }
    }
}
