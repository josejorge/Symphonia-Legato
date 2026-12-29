# API Reference

## SymphoniaLegato.Core

### Models

#### `Pitch`
```csharp
readonly record struct Pitch(NoteName Name, Accidental Accidental, int Octave)
```
- `MidiNumber` — MIDI note number (0–127). Middle C = 60.
- `FromMidi(int midi)` — construct from raw MIDI number.
- `ToString()` — e.g. `"F#4"`, `"Bb3"`.

#### `Duration`
```csharp
readonly record struct Duration(NoteValue Value, int Dots = 0)
```
- `Ticks` — total ticks (1 quarter = 1024).
- Static presets: `Whole`, `Half`, `Quarter`, `Eighth`, `Sixteenth`, etc.

#### `Note`
- `Pitch?` — null means rest.
- `Duration` — value + dots.
- `ChordNotes` — additional pitches forming a chord.
- `Articulation`, `Hand`, `Velocity`, `Fingering`.
- `IsRest`, `IsTiedFrom`, `IsTiedTo`.

#### `Measure`
- `Notes`, `Dynamics`, `TempoMarkings`, `Lyrics`, `Annotations`.
- `AddNote(Note)` — appends note, sets tick offset.
- `UsedTicks`, `RemainingTicks`, `IsFull`.

#### `Staff`
- `Instrument`, `DefaultClef`, `Measures`.
- `Volume` (0–127), `Pan` (0–127), `IsMuted`, `IsSolo`.
- `GetOrAddMeasure(int number, TimeSignature)`.

#### `Score`
- `Parts`, `InitialTimeSignature`, `InitialKeySignature`, `InitialTempo`.
- `CreatePianoScore(string title)` — factory for a linked grand staff.

---

## SymphoniaLegato.NotationEngine

### `ScoreEditor`
```csharp
ScoreEditor(Score score, ILogger<ScoreEditor> logger)
```
- `Execute(IScoreCommand)` — runs command + pushes undo.
- `Undo()`, `Redo()`.
- `CanUndo`, `CanRedo`, `IsDirty`.
- `AddNote(Guid staffId, int measureNumber, Note note)`.
- `AddChordPitch(Guid staffId, int measureNumber, Guid noteId, Pitch pitch)` — stacks a
  pitch onto an existing note (chord entry, added 2026-09-15). No-op on a rest or an
  exact-duplicate pitch.
- `DeleteNote(Guid staffId, int measureNumber, Guid noteId)`.
- `ChangeTimeSignature(int measureNumber, TimeSignature ts)`.
- `ChangeKeySignature(int measureNumber, KeySignature ks)`.
- `AddMeasures(int afterMeasure, int count)`.
- `DeleteMeasure(int measureNumber)`.
- `MarkDirty()` — marks the score dirty and raises `ScoreChanged` without pushing an
  undo entry (added 2026-09-15). For continuous session/mixing controls (mixer
  volume/pan/mute/solo) that shouldn't flood the undo stack — the same treatment
  `Zoom` already gets by never going through `Execute` at all.
- `Transpose(int semitones)` — shifts every note (and chord pitch) in the score by
  the given number of semitones, positive or negative (added 2026-09-15). Respells
  each new pitch via `Pitch.FromMidi` (always sharps for black keys); `Undo`
  restores the exact original `Pitch` values from a snapshot rather than
  transposing back, so original flat/sharp spelling is preserved exactly.

### `StaffPositionCalculator`
- `Calculate(Pitch pitch, Clef clef) → int` — returns staff position (1 = bottom line).
- `GetLedgerLines(int staffPosition) → (int count, bool above)`.
- `FromStaffPosition(int pos, Clef clef, KeySignature key) → Pitch`.

---

## SymphoniaLegato.PlaybackEngine

### `IPlaybackEngine`
- `LoadScoreAsync(Score score)`.
- `PlayAsync()`, `PauseAsync()`, `StopAsync()`, `SeekAsync(TimeSpan)`.
- `State`, `Position`, `Duration`, `TempoMultiplier`, `Loop` (a `LoopRange` of measure numbers, or null).
- `SetStaffVolume/Pan/Muted/Solo(Guid staffId, ...)`.
- `SetOutputDevice(string? deviceName)` — selects the MIDI output device by name for all
  future playback/preview (added 2026-09-15); pass `null` for the system default. Fixes a
  bug where device selection was previously ignored entirely (see `docs/BUGS.md`).
- `PreviewNoteAsync(Pitch pitch, int velocity, int durationMs)`.

### `ScoreToMidiConverter`
- `Convert(Score score, bool includeMetronome = false, bool includeCountIn = false) → MidiFile` —
  `includeCountIn` (added 2026-09-15) shifts every track's music forward by one bar
  and prepends four metronome-click count-in beats sized to the score's initial
  time signature and tempo.
- `ComputeCountInDuration(Score score) → TimeSpan` (static, added 2026-09-15) — the
  wall-clock length of that one-bar count-in, used by `MidiPlaybackEngine` to offset
  seek targets so `SeekAsync` lands on the intended musical position rather than
  inside the count-in.

---

## SymphoniaLegato.LayoutEngine

### `ILayoutEngine`
- `ComputeLayout(Score score, LayoutOptions options) → LayoutResult`.
- `ComputePageLayout(Score score, LayoutOptions options, int pageNumber) → LayoutResult`.

### `LayoutOptions`
- `Zoom` (0.25–8.0), `DPI`, `StaffSpacingPx`, `SystemSpacingPx`, `PageMarginPx`.
- `MeasuresPerSystemHint` (0 = auto), `ForPrinting`.

---

## SymphoniaLegato.ImportExport

### `IScoreImporter`
- `ImportAsync(string filePath) → Task<Score>`.
- Implementations: `MusicXmlImporter`.

### `IScoreExporter`
- `ExportAsync(Score score, string filePath, ExportOptions?)`.
- Implementations: `MusicXmlExporter`.

### `IScoreRepository` (.enscore)
- `LoadAsync(string filePath) → Task<Score?>`.
- `SaveAsync(Score score, string filePath)`.
- `GetRecentAsync(int count) → Task<IReadOnlyList<ScoreMetadata>>`.
