// File: VoiceTests.cs
// Description: Two voices on one staff in the editor: independent rhythm, moving notes between voices, stems, beams, ties, undo and random editing.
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

public sealed class VoiceTests
{
    private readonly Score _score = Score.CreatePianoScore("Test");
    private readonly ScoreEditor _editor;
    private Staff Staff => _score.Parts[0].Staves[0];
    private Measure Bar(int number) => Staff.GetMeasure(number)!;

    public VoiceTests()
    {
        _editor = new ScoreEditor(_score, NullLogger<ScoreEditor>.Instance);
        _editor.AddMeasures(_score.TotalMeasures, 4 - _score.TotalMeasures);
    }

    private static Note N(NoteName name, NoteValue value = NoteValue.Quarter, int voice = 1) =>
        new() { Voice = voice, Pitch = new Pitch(name, Accidental.Natural, 4), Duration = new Duration(value) };

    private Note Add(int measure, Note note, int? index = null) { _editor.InsertNote(Staff.Id, measure, index ?? int.MaxValue, note); return note; }

    private string Show(int measure, int voice) => string.Join(" ", Bar(measure).In(voice).Select(n =>
        $"{(n.IsRest ? "R" : n.Pitch!.Value.Name.ToString())}{(int)n.Duration.Value}{new string('.', n.Duration.Dots)}{(n.TupletGroup is null ? "" : "t")}"));

    [Fact]
    public void EachVoiceHasItsOwnRhythm()
    {
        foreach (var name in new[] { NoteName.C, NoteName.D, NoteName.E, NoteName.F }) Add(1, N(name));
        Bar(1).HasTwoVoices.Should().BeFalse();
        Add(1, N(NoteName.G, NoteValue.Half, voice: 2));
        Add(1, N(NoteName.A, NoteValue.Half, voice: 2));
        Add(1, N(NoteName.B, voice: 2), index: 0); // moves only voice 2 along

        Bar(1).In(1).Select(n => n.TickOffset).Should().Equal(0, 1024, 2048, 3072);
        Bar(1).In(2).Select(n => n.TickOffset).Should().Equal(0, 1024, 3072);
        Bar(1).EndOf(Bar(1).In(1)[^1]).Should().Be(4096);
        Bar(1).UsedIn(1).Should().Be(4096);
        Bar(1).UsedTicks.Should().Be(5120, "the longest voice counts");
    }

    [Fact]
    public void ChangingALength_AndPasting_LeaveTheOtherVoiceAlone()
    {
        var c = Add(1, N(NoteName.C));
        Add(1, N(NoteName.D));
        Add(1, N(NoteName.G, voice: 2));
        Add(1, N(NoteName.A, voice: 2));

        _editor.ChangeDuration(Staff.Id, 1, c.Id, Duration.Half);
        Show(1, 1).Should().Be("C2048");
        Show(1, 2).Should().Be("G1024 A1024");

        _editor.Paste(Staff.Id, 1, 1024, Passage.Copy(Staff, new HashSet<Guid> { c.Id })!, voice: 2);
        Show(1, 1).Should().Be("C2048");
        Show(1, 2).Should().Be("G1024 C2048");
        _editor.Undo();
        Show(1, 2).Should().Be("G1024 A1024");
    }

    [Fact]
    public void DeleteAndUndo_PutTheNoteBackInItsVoice()
    {
        Add(1, N(NoteName.C));
        Add(1, N(NoteName.G, voice: 2));
        var a = Add(1, N(NoteName.A, voice: 2));
        Add(1, N(NoteName.B, voice: 2));
        _editor.DeleteNote(Staff.Id, 1, a.Id);
        Show(1, 2).Should().NotContain("A");
        _editor.Undo();
        Show(1, 1).Should().Be("C1024");
        Show(1, 2).Should().Be("G1024 A1024 B1024");
    }

    [Fact]
    public void MovingNotes_KeepsTheirBeat_AndLeavesRests()
    {
        Add(1, N(NoteName.C));
        var d = Add(1, N(NoteName.D));
        var e = Add(1, N(NoteName.E));

        var (moved, replaced) = _editor.MoveToVoice(Staff.Id, new HashSet<Guid> { d.Id, e.Id }, 2);
        moved.Should().HaveCount(2);
        replaced.Should().Be(0);
        Show(1, 1).Should().Be("C1024 R1024 R1024");
        Show(1, 2).Should().Be("R1024 D1024 E1024");

        // Back again: voice 2 has only rests left, so it goes away.
        _editor.MoveToVoice(Staff.Id, moved.ToHashSet(), 1);
        Show(1, 1).Should().Be("C1024 D1024 E1024");
        Bar(1).HasTwoVoices.Should().BeFalse();
        _editor.Undo();
        _editor.Undo();
        Show(1, 1).Should().Be("C1024 D1024 E1024");
        Bar(1).HasTwoVoices.Should().BeFalse();
    }

    [Fact]
    public void MovingPartOfATuplet_MovesAllOfIt_AndLeavesAPlainRest()
    {
        Add(1, N(NoteName.C));
        _editor.AddTuplet(Staff.Id, 1, 1, N(NoteName.D, NoteValue.Eighth), TupletRatio.Triplet);
        var first = Bar(1).In(1)[1];
        _editor.MoveToVoice(Staff.Id, new HashSet<Guid> { first.Id }, 2).Moved.Should().NotBeEmpty();
        Show(1, 1).Should().Be("C1024 R1024");
        Show(1, 2).Should().Be("R1024 D512t R512t R512t");
    }

    [Fact]
    public void AddingLaterInTheMeasure_FillsWithRests()
    {
        _editor.AddNoteAt(Staff.Id, 1, 2048, N(NoteName.G, voice: 2));
        Show(1, 2).Should().Be("R2048 G1024");
        _editor.AddNoteAt(Staff.Id, 2, 1024, N(NoteName.C, NoteValue.Eighth, voice: 2), TupletRatio.Triplet);
        Show(2, 2).Should().Be("R1024 C512t R512t R512t");
        _editor.Undo();
        _editor.Undo();
        Bar(1).Notes.Should().BeEmpty();
    }

    [Fact]
    public void StemsAndBeams_TellTheVoicesApart()
    {
        // High notes would have stems down and low ones up, if each were alone.
        for (int i = 0; i < 2; i++) Add(1, new Note { Pitch = new Pitch(NoteName.A, Accidental.Natural, 5), Duration = Duration.Eighth });
        Bar(1).Notes.Should().OnlyContain(n => n.Stem == StemDirection.Down);
        for (int i = 0; i < 2; i++) Add(1, N(NoteName.C, NoteValue.Eighth, voice: 2));

        Bar(1).In(1).Should().OnlyContain(n => n.Stem == StemDirection.Up);
        Bar(1).In(2).Should().OnlyContain(n => n.Stem == StemDirection.Down);
        Bar(1).Notes.Select(n => n.BeamGroup).Should().Equal(1, 1, 2, 2);
    }

    [Fact]
    public void ATie_GoesToTheNextNoteOfItsOwnVoice()
    {
        var held = Add(1, N(NoteName.C, NoteValue.Whole, voice: 2));
        Add(1, N(NoteName.G));
        Add(2, N(NoteName.G));
        var end = Add(2, N(NoteName.C, voice: 2));
        _editor.SetTie(Staff.Id, 1, held.Id, true);
        end.IsTiedFrom.Should().BeTrue();
        Bar(2).In(1)[0].IsTiedFrom.Should().BeFalse();
    }

    [Fact]
    public void RandomEditing_KeepsBothVoicesSound_AndUndoesCompletely()
    {
        var random = new Random(11);
        NoteValue[] values = [NoteValue.Half, NoteValue.Quarter, NoteValue.Eighth];
        int commands = 0, moves = 0;
        _editor.CommandExecuted += (_, _) => commands++;
        for (int step = 0; step < 800; step++)
        {
            int number = random.Next(1, 5), voice = random.Next(1, 3);
            var bar = Bar(number);
            var line = bar.In(voice);
            var value = values[random.Next(values.Length)];
            var some = line.Count > 0 ? line[random.Next(line.Count)] : null;
            string other = Show(number, 3 - voice);
            bool otherMayChange = false;
            switch (random.Next(7))
            {
                case 0 when (int)value <= bar.RemainingIn(voice):
                    int at = random.Next(line.Count + 1);
                    // Never into the middle of a tuplet: the editor writes on its rests instead.
                    if (at > 0 && at < line.Count && line[at].TupletGroup is { } g && line[at - 1].TupletGroup == g) at = line.Count;
                    Add(number, N(NoteName.D, value, voice), at); break;
                case 1 when some is not null: _editor.ChangeDuration(Staff.Id, number, some.Id, new Duration(value)); break;
                case 2 when some is not null: _editor.DeleteNote(Staff.Id, number, some.Id); break;
                case 3 when some is { TupletGroup: null }: _editor.MakeTuplet(Staff.Id, number, some.Id, TupletRatio.Triplet); break;
                case 4 when bar.RemainingIn(voice) >= 2048:
                    _editor.AddNoteAt(Staff.Id, number, bar.UsedIn(voice) + 1024, N(NoteName.F, NoteValue.Quarter, voice)); break;
                case 5 or 6 when some is not null:
                    var chosen = line.Skip(random.Next(line.Count)).Take(3).Select(n => n.Id).ToHashSet();
                    otherMayChange = true;
                    if (_editor.MoveToVoice(Staff.Id, chosen, 3 - voice).Moved.Count > 0) moves++;
                    break;
            }
            if (!otherMayChange) Show(number, 3 - voice).Should().Be(other, "only one voice was edited");
            Check();
        }
        commands.Should().BeGreaterThan(300);
        moves.Should().BeGreaterThan(50);
        for (int i = 0; i < commands; i++) _editor.Undo();
        Staff.Measures.Should().OnlyContain(m => m.Notes.Count == 0);
    }

    private void Check()
    {
        foreach (var m in Staff.Measures)
        {
            m.Notes.Select(n => n.Voice).Should().BeInAscendingOrder();
            m.UsedTicks.Should().BeLessThanOrEqualTo(m.TimeSignature.TicksPerMeasure);
            for (int voice = 1; voice <= Measure.MaxVoices; voice++)
            {
                var line = m.In(voice);
                if (line.Count > 0) line[0].TickOffset.Should().Be(0);
                for (int i = 1; i < line.Count; i++)
                    (line[i].TickOffset - line[i - 1].TickOffset - line[i - 1].Duration.Ticks).Should().BeInRange(0, 1);
            }
            foreach (var g in m.Notes.Where(n => n.TupletGroup is not null).GroupBy(n => n.TupletGroup))
            {
                g.Select(n => n.Voice).Distinct().Should().ContainSingle();
                (m.Notes.IndexOf(g.Last()) - m.Notes.IndexOf(g.First()) + 1).Should().Be(g.Count(), "a tuplet is not interrupted");
                (g.Sum(n => n.Duration.Exact) % (32 * Duration.Resolution)).Should().Be(0, "a tuplet is complete");
            }
        }
        Staff.Measures.SelectMany(m => m.Notes).Select(n => n.Id).Should().OnlyHaveUniqueItems();
    }
}
