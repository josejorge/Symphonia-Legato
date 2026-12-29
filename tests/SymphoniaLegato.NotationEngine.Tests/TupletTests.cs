// File: TupletTests.cs
// Description: Checks triplets and other tuplets: exact timing, entry, deletion, copying, beams and undo.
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

public sealed class TupletTests
{
    private const int Quarter = 1024;
    private readonly Score _score = Score.CreatePianoScore("Test");
    private readonly ScoreEditor _editor;
    private Staff Staff => _score.Parts[0].Staves[0];
    private Measure Bar(int number) => Staff.GetMeasure(number)!;

    public TupletTests()
    {
        _editor = new ScoreEditor(_score, NullLogger<ScoreEditor>.Instance);
        _editor.AddMeasures(_score.TotalMeasures, 4 - _score.TotalMeasures);
    }

    private static Note N(NoteName name, NoteValue value = NoteValue.Eighth, int dots = 0) =>
        new() { Pitch = new Pitch(name, Accidental.Natural, 4), Duration = new Duration(value, dots) };

    private Note Add(int measure, Note note) { _editor.AddNote(Staff.Id, measure, note); return note; }

    /// <summary>Appends a filled eighth triplet C D E.</summary>
    private List<Note> AddTriplet(int measure)
    {
        int index = Bar(measure).Notes.Count;
        _editor.AddTuplet(Staff.Id, measure, index, N(NoteName.C), TupletRatio.Triplet);
        _editor.SetInTuplet(Staff.Id, measure, Bar(measure).Notes[index + 1].Id, N(NoteName.D)).Should().Be(0);
        _editor.SetInTuplet(Staff.Id, measure, Bar(measure).Notes[index + 2].Id, N(NoteName.E)).Should().Be(0);
        return Bar(measure).Notes.GetRange(index, 3);
    }

    private string Show(int measure) => string.Join(" ", Bar(measure).Notes.Select(n =>
        $"{(n.IsRest ? "R" : n.Pitch!.Value.Name.ToString())}{(int)n.Duration.Value}{new string('.', n.Duration.Dots)}{(n.TupletGroup is null ? "" : "t")}"));

    private void CheckMeasures()
    {
        foreach (var m in Staff.Measures)
        {
            m.UsedTicks.Should().BeLessThanOrEqualTo(m.TimeSignature.TicksPerMeasure);
            for (int i = 1; i < m.Notes.Count; i++)
                (m.Notes[i].TickOffset - m.Notes[i - 1].TickOffset - m.Notes[i - 1].Duration.Ticks).Should().BeInRange(0, 1, "notes follow each other and never overlap");
            foreach (var g in m.Notes.Where(n => n.TupletGroup is not null).GroupBy(n => n.TupletGroup))
            {
                (g.Sum(n => n.Duration.Exact) % (32 * Duration.Resolution)).Should().Be(0, "a tuplet is complete");
                var at = g.Select(n => m.Notes.IndexOf(n)).ToList();
                (at[^1] - at[0] + 1).Should().Be(at.Count, "a tuplet is not interrupted");
                g.Select(n => n.Duration.Tuplet).Distinct().Should().ContainSingle();
            }
            m.Notes.Where(n => n.Duration.Tuplet.IsTuplet != n.TupletGroup.HasValue).Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData(2), InlineData(3), InlineData(4), InlineData(5), InlineData(6), InlineData(7), InlineData(9)]
    public void EveryTuplet_AddsUpExactly(int notes)
    {
        var ratio = TupletRatio.For(notes);
        var bar = new Measure();
        for (int i = 0; i < notes; i++) bar.AddNote(new Note { Duration = new Duration(NoteValue.Sixteenth, 0, ratio) });
        bar.UsedTicks.Should().Be(ratio.Normal * 256);
        bar.Notes.Zip(bar.Notes.Skip(1)).Should().OnlyContain(p => p.First.TickOffset + p.First.Duration.Ticks <= p.Second.TickOffset);
    }

    [Fact]
    public void FirstNote_MakesACompleteTriplet_AndTheNextOnesFillIt()
    {
        _editor.AddTuplet(Staff.Id, 1, 0, N(NoteName.C), TupletRatio.Triplet);
        Show(1).Should().Be("C512t R512t R512t");
        Bar(1).UsedTicks.Should().Be(Quarter);
        _editor.Undo();
        Bar(1).Notes.Should().BeEmpty();

        AddTriplet(1);
        Add(1, N(NoteName.F, NoteValue.Quarter)).TickOffset.Should().Be(Quarter);
        Show(1).Should().Be("C512t D512t E512t F1024");
        CheckMeasures();
        for (int i = 0; i < 4; i++) _editor.Undo();
        Bar(1).Notes.Should().BeEmpty();
        for (int i = 0; i < 4; i++) _editor.Redo();
        Show(1).Should().Be("C512t D512t E512t F1024");
        CheckMeasures();
    }

    [Fact]
    public void DifferentLengths_FitInOneTriplet()
    {
        _editor.AddTuplet(Staff.Id, 1, 0, N(NoteName.C), TupletRatio.Triplet);
        _editor.SetInTuplet(Staff.Id, 1, Bar(1).Notes[1].Id, N(NoteName.D, NoteValue.Quarter)).Should().Be(0);
        Show(1).Should().Be("C512t D1024t");
        _editor.SetInTuplet(Staff.Id, 1, Bar(1).Notes[1].Id, N(NoteName.D, NoteValue.Half)).Should().BeNull("it would leave the triplet");
        _editor.ChangeDuration(Staff.Id, 1, Bar(1).Notes[1].Id, Duration.Eighth).Should().Be(0);
        Show(1).Should().Be("C512t D512t R512t");
        _editor.ChangeDuration(Staff.Id, 1, Bar(1).Notes[0].Id, Duration.Quarter).Should().Be(1);
        Show(1).Should().Be("C1024t R512t");
        CheckMeasures();
    }

    [Fact]
    public void DeletedNote_LeavesARest_UntilTheTripletIsSilent()
    {
        var notes = AddTriplet(1);
        Add(1, N(NoteName.F));
        _editor.DeleteNote(Staff.Id, 1, notes[1].Id);
        Show(1).Should().Be("C512t R512t E512t F512");
        _editor.DeleteNotes(Staff.Id, new HashSet<Guid> { notes[0].Id, notes[2].Id });
        Show(1).Should().Be("F512");
        _editor.Undo();
        _editor.Undo();
        Show(1).Should().Be("C512t D512t E512t F512");
        CheckMeasures();
    }

    [Fact]
    public void NoteBecomesTriplet_AndBack()
    {
        var note = Add(1, N(NoteName.G, NoteValue.Quarter));
        _editor.MakeTuplet(Staff.Id, 1, note.Id, TupletRatio.Triplet).Should().BeTrue();
        Show(1).Should().Be("G512t R512t R512t");
        _editor.RemoveTuplet(Staff.Id, 1, note.Id).Should().Be(0);
        Show(1).Should().Be("G1024");

        var dotted = Add(1, N(NoteName.A, NoteValue.Quarter, 1));
        _editor.MakeTuplet(Staff.Id, 1, dotted.Id, TupletRatio.Triplet).Should().BeFalse("a dotted note is not two halves");
        _editor.MakeTuplet(Staff.Id, 1, dotted.Id, TupletRatio.For(2)).Should().BeTrue();
        Show(1).Should().Be("G1024 A512t R512t");
        CheckMeasures();
    }

    [Fact]
    public void CopyingPartOfATriplet_TakesTheWholeRhythm()
    {
        var notes = AddTriplet(1);
        var passage = Passage.Copy(Staff, new HashSet<Guid> { notes[1].Id })!;
        _editor.Paste(Staff.Id, 2, Quarter, passage);
        _editor.Paste(Staff.Id, 2, 2 * Quarter, passage);
        Show(2).Should().Be("R1024 R512t D512t R512t R512t D512t R512t");
        Bar(2).Notes.Select(n => n.TupletGroup).OfType<Guid>().Distinct().Should().HaveCount(2, "each paste is its own triplet");
        CheckMeasures();
    }

    [Fact]
    public void Pasting_NeverCutsATripletInTwo()
    {
        var notes = AddTriplet(1);
        var quarter = Add(2, N(NoteName.F, NoteValue.Quarter));
        var one = Passage.Copy(Staff, new HashSet<Guid> { quarter.Id })!;
        _editor.Paste(Staff.Id, 1, notes[1].TickOffset, one).Pasted.Should().BeEmpty("that is inside the triplet");

        var triplet = Passage.Copy(Staff, notes.Select(n => n.Id).ToHashSet())!;
        _editor.Paste(Staff.Id, 3, 3 * Quarter + 512, triplet).Pasted.Should().BeEmpty("it would cross the bar line");
        Show(1).Should().Be("C512t D512t E512t");

        var eighth = Add(2, N(NoteName.G));
        _editor.Paste(Staff.Id, 1, 0, Passage.Copy(Staff, new HashSet<Guid> { eighth.Id })!).Replaced.Should().Be(3);
        Show(1).Should().Be("G512", "a half-covered triplet goes altogether");
    }

    [Fact]
    public void TripletsAreBeamedOnTheirOwn()
    {
        AddTriplet(1);
        AddTriplet(1);
        Bar(1).Notes.Select(n => n.BeamGroup).Should().Equal(1, 1, 1, 2, 2, 2);
    }

    [Fact]
    public void RandomEditing_KeepsMeasuresSound_AndUndoesCompletely()
    {
        var random = new Random(7);
        NoteValue[] values = [NoteValue.Quarter, NoteValue.Eighth, NoteValue.Sixteenth];
        string All() => string.Join("|", Enumerable.Range(1, _score.TotalMeasures).Select(Show));
        int commands = 0;
        _editor.CommandExecuted += (_, _) => commands++;
        for (int step = 0; step < 600; step++)
        {
            int number = random.Next(1, 5);
            var bar = Bar(number);
            var value = values[random.Next(values.Length)];
            var ratio = TupletRatio.For(random.Next(2, 8));
            var some = bar.Notes.Count > 0 ? bar.Notes[random.Next(bar.Notes.Count)] : null;
            switch (random.Next(7))
            {
                case 0 when (int)value * ratio.Normal <= bar.RemainingTicks:
                    _editor.AddTuplet(Staff.Id, number, bar.Notes.Count, N(NoteName.C, value), ratio); break;
                case 1 when (int)value <= bar.RemainingTicks: Add(number, N(NoteName.D, value)); break;
                case 2 when some is not null: _editor.ChangeDuration(Staff.Id, number, some.Id, new Duration(value, random.Next(2))); break;
                case 3 when some is not null: _editor.DeleteNote(Staff.Id, number, some.Id); break;
                case 4 when some is not null:
                    var chosen = bar.Notes.Skip(random.Next(bar.Notes.Count)).Take(3).Select(n => n.Id).ToHashSet();
                    var target = Bar(random.Next(1, 5));
                    int tick = target.Notes.Count > 0 ? target.Notes[random.Next(target.Notes.Count)].TickOffset : 0;
                    _editor.Paste(Staff.Id, target.Number, tick, Passage.Copy(Staff, chosen)!); break;
                case 5 when some is { TupletGroup: null }: _editor.MakeTuplet(Staff.Id, number, some.Id, ratio); break;
                case 6 when some is { TupletGroup: not null }: _editor.RemoveTuplet(Staff.Id, number, some.Id); break;
            }
            CheckMeasures();
        }
        commands.Should().BeGreaterThan(200);
        for (int i = 0; i < commands; i++) _editor.Undo();
        All().Should().Be("|||");
    }
}
