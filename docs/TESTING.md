# Testing Guide

## Test Projects

| Project | Scope |
|---|---|
| `SymphoniaLegato.Core.Tests` | Domain models — Pitch, Duration, Note, Score |
| `SymphoniaLegato.NotationEngine.Tests` | ScoreEditor, undo/redo, StaffPositionCalculator |
| `SymphoniaLegato.PlaybackEngine.Tests` | ScoreToMidiConverter, MetronomeEngine, the real playback engine (muted) |
| `SymphoniaLegato.Integration.Tests` | Layout, save/open round trips, import, export, analysis, git history |
| `SymphoniaLegato.Desktop.Tests` | The real main window, driven by simulated clicks and keys |

## Running Tests

```bash
# All tests
dotnet test

# Single project
dotnet test tests/SymphoniaLegato.Core.Tests --verbosity normal

# With coverage (Coverlet)
dotnet test --collect:"XPlat Code Coverage" --results-directory TestResults

# HTML report (requires reportgenerator global tool)
dotnet tool install -g dotnet-reportgenerator-globaltool
reportgenerator \
  -reports:"TestResults/**/coverage.cobertura.xml" \
  -targetdir:"TestResults/Report" \
  -reporttypes:Html
```

## Coverage Target

80% line coverage across all Core libraries.

## Test Naming Convention

```
MethodName_StateUnderTest_ExpectedBehaviour
```

Example: `MidiNumber_ComputesCorrectly`, `Undo_RemovesAddedNote`

## Integration Tests

They build scores in code, need no UI, and write only to temporary folders.

## UI Tests

`UiHarness` opens the real `MainWindow` on Avalonia's headless platform with real Skia
rendering, and offers helpers phrased as user actions (`ClickStaff`, `Press`, `ByTip`). Only
the MIDI engine and the settings folder are replaced. Set `SYMPHONIA_SHOTS` to a folder to save
screenshots. A UI bug counts as fixed only once a test here reproduces it and then passes.

## Performance Targets

There is no benchmark project yet; these are goals, not measurements:
- `LayoutBenchmark.ComputeLayout` — target < 50ms for 100-measure score
- `MusicXmlImportBenchmark` — target < 200ms for typical file
- `MidiConvertBenchmark` — target < 10ms for 100-measure score
