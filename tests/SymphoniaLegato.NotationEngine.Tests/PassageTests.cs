// File: PassageTests.cs
// Description: Copying, pasting and changing note lengths: rhythm, bar lines, ties, slurs and undo.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.0

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SymphoniaLegato.Core.Models;
using Xunit;

namespace SymphoniaLegato.NotationEngine.Tests;

public sealed class PassageTests
{
    private const int Quarter = 1024;

    private readonly Score _score = Score.CreatePianoScore("Test");
    private readonly ScoreEditor _editor;
    private Staff Staff => _score.Parts[0].Staves[0];

    public PassageTests()
    {
        _editor = new ScoreEditor(_score, NullLogger<ScoreEditor>.Instance);
        _editor.AddMeasures(_score.TotalMeasures, 4 - _score.TotalMeasures);
    }

    private Note Add(int measure, Duration duration, NoteName? name = NoteName.C)
    {
        var note = new Note { Duration = duration, Pitch = name is { } n ? new Pitch(n, Accidental.Natural, 4) : null };
        _editor.AddNote(Staff.Id, measure, note);
        return note;
    }

    /// <summary>A measure as text, e.g. "C:Quarter R:Half".</summary>
    private string Show(int measure) => string.Join(" ", Staff.GetMeasure(measure)!.Notes
        .Select(n => $"{(n.IsRest ? "R" : n.Pitch!.Value.Name.ToString())}{(n.IsTiedTo ? "~" : "")}:{n.Duration}"));

    private Passage CopyOf(params Note[] notes) => Passage.Copy(Staff, notes.Select(n => n.Id).ToHashSet())!;

    /// <summary>No measure may be overfull, and notes must sit back to back.</summary>
    private void CheckMeasures()
    {
        foreach (var m in _score.Parts.SelectMany(p => p.Staves).SelectMany(s => s.Measures))
        {
            m.UsedTicks.Should().BeLessThanOrEqualTo(m.TimeSignature.TicksPerMeasure);
            int tick = 0;
            foreach (var n in m.Notes) { n.TickOffset.Should().Be(tick); tick += n.Duration.Ticks; }
        }
    }

    [Fact]
    public void ShorterNote_LeavesARest_SoLaterNotesKeepTheirBeat()
    {
        var c = Add(1, Duration.Half);
        var d = Add(1, Duration.Half, NoteName.D);
        _editor.ChangeDuration(Staff.Id, 1, c.Id, Duration.Quarter).Should().Be(0);
        Show(1).Should().Be("C:Quarter R:Quarter D:Half");
        d.TickOffset.Should().Be(2 * Quarter);
        CheckMeasures();
        _editor.Undo();
        Show(1).Should().Be("C:Half D:Half");
        _editor.Redo();
        Show(1).Should().Be("C:Quarter R:Quarter D:Half");
    }

    [Fact]
    public void ShorterLastNote_JustLeavesRoom()
    {
        var c = Add(1, Duration.Half);
        _editor.ChangeDuration(Staff.Id, 1, c.Id, Duration.Eighth);
        Show(1).Should().Be("C:Eighth");
    }

    [Fact]
    public void LongerNote_TakesThePlaceOfWhatFollows()
    {
        var c = Add(1, Duration.Quarter);
        Add(1, Duration.Quarter, NoteName.D);
        Add(1, Duration.Quarter, NoteName.E);
        var f = Add(1, Duration.Quarter, NoteName.F);
        _editor.ChangeDuration(Staff.Id, 1, c.Id, Duration.DottedQuarter).Should().Be(1);
        Show(1).Should().Be("C:Quarter. R:Eighth E:Quarter F:Quarter");
        f.TickOffset.Should().Be(3 * Quarter);
        _editor.Undo();
        Show(1).Should().Be("C:Quarter D:Quarter E:Quarter F:Quarter");
    }

    [Fact]
    public void LengthThatCrossesTheBarLine_IsRefused()
    {
        Add(1, Duration.DottedHalf);
        var d = Add(1, Duration.Quarter, NoteName.D);
        _editor.ChangeDuration(Staff.Id, 1, d.Id, Duration.Half).Should().BeNull();
        Show(1).Should().Be("C:Half. D:Quarter");
    }

    [Fact]
    public void ChangingLength_KeepsMarksAndSlurs()
    {
        var c = Add(1, Duration.Quarter);
        var d = Add(1, Duration.Quarter, NoteName.D);
        _editor.AddSlur(Staff.Id, 1, new Slur { StartNoteId = c.Id, EndNoteId = d.Id, StartMeasure = 1, EndMeasure = 1 });
        _editor.SetArticulation(Staff.Id, 1, c.Id, Articulation.Staccato);
        _editor.ChangeDuration(Staff.Id, 1, c.Id, Duration.Eighth);
        var changed = Staff.GetMeasure(1)!.Notes[0];
        changed.Id.Should().Be(c.Id, "the slur refers to it");
        changed.Articulation.Should().Be(Articulation.Staccato);
    }

    [Fact]
    public void Paste_OverwritesFromTheBeat_AndUndoesInOneStep()
    {
        var c = Add(1, Duration.Quarter);
        var d = Add(1, Duration.Eighth, NoteName.D);
        foreach (var name in new[] { NoteName.E, NoteName.F, NoteName.G, NoteName.A }) Add(2, Duration.Quarter, name);
        var (pasted, replaced) = _editor.Paste(Staff.Id, 2, Quarter, CopyOf(c, d));
        Show(2).Should().Be("E:Quarter C:Quarter D:Eighth R:Eighth A:Quarter");
        pasted.Should().HaveCount(2).And.NotContain(c.Id);
        replaced.Should().Be(2);
        CheckMeasures();
        _editor.Undo();
        Show(2).Should().Be("E:Quarter F:Quarter G:Quarter A:Quarter");
    }

    [Fact]
    public void Paste_AcrossABarLine_SplitsAndTies()
    {
        var c = Add(1, Duration.Half);
        _editor.Paste(Staff.Id, 2, 3 * Quarter, CopyOf(c));
        Show(2).Should().Be("R:Half. C~:Quarter");
        Show(3).Should().Be("C:Quarter");
        CheckMeasures();
    }

    [Fact]
    public void Paste_PastTheEnd_AddsMeasuresToEveryStaff_AndUndoRemovesThem()
    {
        var c = Add(1, Duration.Whole);
        var d = Add(2, Duration.Whole, NoteName.D);
        _editor.Paste(Staff.Id, 4, 0, CopyOf(c, d));
        Show(5).Should().Be("D:Whole");
        _score.Parts[0].Staves.Should().OnlyContain(s => s.Measures.Count == 5);
        _editor.Undo();
        _score.TotalMeasures.Should().Be(4);
        _editor.Redo();
        Show(5).Should().Be("D:Whole");
    }

    [Fact]
    public void Copy_TurnsBlankBeatsIntoRests()
    {
        var c = Add(1, Duration.Quarter); // the other three beats are blank
        var d = Add(2, Duration.Quarter, NoteName.D);
        _editor.Paste(Staff.Id, 3, 0, CopyOf(c, d));
        Show(3).Should().Be("C:Quarter R:Half.");
        Show(4).Should().Be("D:Quarter");
    }

    [Fact]
    public void Paste_IntoAShorterMeter_NeverOverfillsAMeasure()
    {
        _editor.ChangeTimeSignature(3, new TimeSignature(3, 4));
        var c = Add(1, Duration.Whole);
        _editor.Paste(Staff.Id, 3, 0, CopyOf(c));
        Show(3).Should().Be("C~:Half.");
        Show(4).Should().Be("C:Quarter");
        CheckMeasures();
    }

    [Fact]
    public void Paste_BringsSlursTiesAndChords_ButNotATieToANoteLeftBehind()
    {
        var a = Add(1, Duration.Quarter);
        var b = Add(1, Duration.Quarter);
        var c = Add(1, Duration.Quarter);
        _editor.AddChordPitch(Staff.Id, 1, a.Id, new Pitch(NoteName.E, Accidental.Natural, 4));
        _editor.SetTie(Staff.Id, 1, a.Id, true);
        _editor.SetTie(Staff.Id, 1, b.Id, true);
        _editor.AddSlur(Staff.Id, 1, new Slur { StartNoteId = a.Id, EndNoteId = b.Id, StartMeasure = 1, EndMeasure = 1 });
        _editor.AddSlur(Staff.Id, 1, new Slur { StartNoteId = a.Id, EndNoteId = c.Id, StartMeasure = 1, EndMeasure = 1 });

        var (pasted, _) = _editor.Paste(Staff.Id, 3, 0, CopyOf(a, b));
        var target = Staff.GetMeasure(3)!;
        target.Notes.Select(n => n.IsTiedTo).Should().Equal(true, false);
        target.Notes[0].ChordNotes.Should().ContainSingle();
        target.Slurs.Should().ContainSingle("the other slur ends outside the copied notes")
            .Which.EndNoteId.Should().Be(pasted[1]);
        _editor.Undo();
        target.Slurs.Should().BeEmpty();
    }

    [Fact]
    public void DeleteNotes_IsOneUndoStep()
    {
        var c = Add(1, Duration.Quarter);
        Add(1, Duration.Quarter, NoteName.D);
        var e = Add(2, Duration.Quarter, NoteName.E);
        _editor.DeleteNotes(Staff.Id, new HashSet<Guid> { c.Id, e.Id });
        Show(1).Should().Be("D:Quarter");
        Show(2).Should().BeEmpty();
        _editor.Undo();
        Show(1).Should().Be("C:Quarter D:Quarter");
        Show(2).Should().Be("E:Quarter");
    }

    /// <summary>Hundreds of random edits: measures stay valid, and undoing everything gives
    /// back exactly the starting music, redoing it exactly the final music.</summary>
    [Theory, InlineData(1), InlineData(2), InlineData(3), InlineData(4)]
    public void RandomEdits_NeverBreakMeasures_AndUndoExactly(int seed)
    {
        var random = new Random(seed);
        var lengths = new[] { Duration.Half, Duration.Quarter, Duration.DottedQuarter, Duration.Eighth, Duration.Sixteenth };
        for (int m = 1; m <= 4; m++)
            for (int i = 0; i < 4; i++) Add(m, Duration.Quarter, (NoteName)random.Next(7));
        _editor.ChangeTimeSignature(4, new TimeSignature(4, 4));

        string Whole() => string.Join("|", Staff.Measures.OrderBy(m => m.Number).Select(m => Show(m.Number)));
        string before = Whole();
        int steps = 0;
        for (int i = 0; i < 200; i++)
        {
            var notes = Staff.Measures.OrderBy(m => m.Number).SelectMany(m => m.Notes.Select(n => (m.Number, Note: n))).ToList();
            if (notes.Count == 0) break;
            var (number, note) = notes[random.Next(notes.Count)];
            if (random.Next(3) > 0)
            {
                if (_editor.ChangeDuration(Staff.Id, number, note.Id, lengths[random.Next(lengths.Length)]) is not null) steps++;
            }
            else
            {
                int from = random.Next(notes.Count);
                var run = notes.Skip(from).Take(1 + random.Next(5)).Select(n => n.Note).ToArray();
                _editor.Paste(Staff.Id, number, note.TickOffset, CopyOf(run));
                steps++;
            }
            CheckMeasures();
        }
        string after = Whole();
        for (int i = 0; i < steps; i++) _editor.Undo();
        Whole().Should().Be(before);
        for (int i = 0; i < steps; i++) _editor.Redo();
        Whole().Should().Be(after);
    }
}
