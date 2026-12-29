<!--
File: CHANGELOG.md
Description: Project documentation: changelog.
Author: Jose-Jorge HERNANDEZ
Company: Parlee Conseiller, Inc.
Date: 2026-06-01
Last edit date: 2026-12-28
Version: 1.11.0
-->
# Changelog

**Symphonia Legato** by Jose Jorge Hernandez.
All notable changes are documented here.
Format: [Semantic Versioning](https://semver.org/).

---

## [Unreleased]

## [7.0.0] — 2026-12-28

### Added
- **Pen tray**: note lengths, voices, accidentals, ties and slurs sit in one row right above the piano keys.
- **Drawers** in the pen tray, *Expression*, *Signs* and *Repeats*, show every mark as it looks on paper and stay open
  while you pick several. New in them: staccatissimo, trill, mordent, turn, *ppp*, *fff* and *sfz*.
- **Note card**: clicking a written note opens its own tools beside it. Escape or going on writing closes it.

### Changed
- New colours, ebony, ivory and brass, with a strip of red felt above the keys. The old blue accent looked the same as
  the blue of the right hand's notes.
- The buttons for notes, rests, accidentals and marks are drawn with the sheet's own music font.
- The two crowded rows of small buttons at the top are gone. Zoom moved to the status bar, which is no longer bright blue.

## [6.0.0] — 2026-12-28

### Added
- **Two voices on one staff**, e.g. a melody over held notes in the same hand. Voice buttons **1** and **2** in the
  palette, or Alt+1 and Alt+2, choose where new notes go; clicking a note changes to its voice. In selection mode the
  same buttons move the selected notes to the other voice.
- Clicking above or below a note of the other voice writes on that note's beat, with rests before it.
- Where both voices are used, voice 1 has its stems up and voice 2 down, rests move out of the way, and noteheads
  that would collide stand side by side.
- Playback and the learning mode play both voices. A key that both want at once is pressed once.
- `.enscore` and MusicXML files keep both voices. Third and fourth voices from other programs join the chords of the
  first two where they start together; the status bar says how many notes were left out.

### Changed
- Selecting, copying, pasting, changing lengths, ties and beams work within one voice.
- `Measure`: `RemainingIn(voice)` replaces `RemainingTicks` and `IsFull`, and `InsertNote` counts within the note's voice.

## [5.4.0] — 2026-12-28

### Added
- **Practice loop**: select notes and press Loop (or L) to play just their measures over and over. The measures are
  shaded on the sheet, and two number boxes next to the button change them, also while playing.
- "Wait for me" goes round the loop too, and tells how many wrong keys the last round had.
- With the count-in on, each round of the loop is counted in.

### Changed
- A loop without selected notes ends after the last measure with music, and keeps the silence at the end of a measure,
  so the beat stays steady from round to round.
- `IPlaybackEngine`: `Loop` (a range of measures) replaces `IsLooping`, `LoopStart` and `LoopEnd`.

## [5.3.0] — 2026-12-28

### Fixed
- **Opening the File menu crashed the program**, and unsaved music was lost with it. The style for the entries of
  "Recent Files" also applied to that item itself.

### Added
- Tests that open every menu, submenu and toolbar drop-down with real clicks.

## [5.2.0] — 2026-12-28

### Added
- **Triplets and other tuplets** (2, 4, 5, 6 or 7 notes): a **3** button and a menu beside it in the
  palette, or Ctrl+2 to Ctrl+7. The first note creates the whole group with rests, and the next notes
  replace those rests. In selection mode the same button divides the selected note, or undoes that.
- Numbers and brackets are drawn on screen and in PNG, PDF and SVG. Playback, the learning mode, MIDI
  export, copy and paste, and undo all handle tuplets.
- Tuplets are saved in `.enscore` and MusicXML, and read from other programs' files, which used to
  have them rounded. Only incomplete or nested tuplets are still rounded, with a message.

### Changed
- Deleting a note of a tuplet leaves a rest, so the others keep their beat. The group goes with its last note.
- MusicXML files use 10080 time units per quarter note, so tuplet lengths are exact.
- A connected MIDI piano moved to the end of the learning mode's roadmap.

### Removed
- `TupletEngine`, which nothing used.

## [5.1.0] — 2026-12-28

### Added
- **Learning mode** under the piano keys. **Learn** lights each key for as long as its note lasts while
  the sheet plays: blue for the right hand, red for the left, paler for the keys that come next, with
  the finger number if the score has one.
- **Wait for me**: the music waits until the lit keys are pressed. Practise one hand and the app plays
  the other. Wrong keys flash orange and are counted. Clicking a note on the sheet continues from there.
- While learning, piano keys do not write notes, and enough octaves are shown for the whole piece.

### Changed
- The MIDI converter and the learning mode take their notes from one place, `Performance`.
- Scan import is on hold in the roadmap until installing Audiveris has been cleared.

## [5.0.0] — 2026-12-28

### Added
- **Real music symbols**: clefs, notes, rests, flags, accidentals, time signatures, articulations and
  dynamics come from the Leland font, on screen and in PNG, PDF and SVG. The font is built in.
- **Repeat signs, first and second endings, and double, final and dashed bar lines** in the palette.
  They apply to both hands, can be undone, and are saved in `.enscore` and MusicXML.
- **Playback follows repeats and endings**, with the cursor, metronome, measure number and
  "play from here". Exported MIDI files contain the repeats written out.
- A brace and joined bar lines for the two staves of a piano.

### Changed
- Screen and SVG share one set of drawing rules (`Engraving`), so exports match the screen.
- Dynamics move down to stay clear of low notes.

### Removed
- `BarlineType.RepeatBoth`: an end sign followed by a start sign is drawn as one.
- The unused `VoltaBracket` class; endings are now stored in `Measure.Endings`.

## [4.2.0] — 2026-12-28

### Added
- **Change the length of a note already on the sheet**: Q / W (shorter / longer), Edit menu, or the
  note palette in selection mode. Other notes keep their beat. A length that would cross the bar line
  is refused.
- **Select several notes** on a staff: Shift+click, Shift+← / →, Ctrl+A. Delete and the ↑ / ↓ keys act
  on all of them, as one undo step.
- **Cut, copy and paste** (toolbar, Edit menu, Ctrl+X / C / V), between staves and between scores.
  Pasting replaces from the selected note on, splits and ties notes at bar lines, and adds measures
  at the end if needed. Slurs, ties, chords, articulations, fingering and lyrics are copied.
- `docs/FEATURE_PORTING.md`: what can be taken from MuseScore and Audiveris.

### Changed
- In selection mode the palette shows the length of the selected note.
- Shift+click on the staff extends the selection instead of writing a note.
- `NoteSequencer` moved from ImportExport to Core, shared by importing and pasting.

## [4.1.0] — 2026-12-28

Fixes from trying 4.0.0 by hand. That release's tests passed, but nobody had looked at every panel.

### Added
- **Note palette** at the top of the window: labelled groups with drawn symbols for note lengths,
  rests, accidentals, articulations, ties, slurs, dynamics, hairpins, clef, key and time.
- **New line** button (Ctrl+Enter), and Score ▸ Start or Join Line at Current Measure. Line breaks
  are saved with the score and can be undone.
- **Piano keys write notes** at the caret, spelled for the key signature; Shift+click adds to the chord.
- The measure that receives typed or played notes is highlighted.
- Application icon (window, taskbar and .exe), generated by `tools/make_icon.ps1`.

### Changed
- Mixer, Metronome, Version history and AI assistant redesigned as one side panel, shown one at a time.
- Toolbar icons are drawn, not emoji, and wrap to a second row in narrow windows.
- In selection mode, accidental buttons change the selected note. The sheet is centred.

### Fixed
- The metronome panel made no sound.
- The first note or click after starting was almost silent.
- The light theme left text boxes and lists dark; coloured buttons had unreadable text.
- Cut-off or overlapping text in the About, MIDI, Score Properties and Shortcuts dialogs.

## [4.0.0] — 2026-12-28

Stabilisation release. A new test project drives the real main window; run against the
previous code, 19 of its first 25 tests failed.

### Fixed — note entry and navigation
- Dot, Rest, entry-mode, Metronome and AI toggles did nothing (each click toggled twice).
- Notes on ledger lines could not be entered by clicking.
- Clicking between two notes now inserts; clicking above or below a note builds a chord.
- Ctrl shortcuts, Ctrl+Z/Y, arrow keys, and Space after a toolbar click now work.
- Deleting a note and typing continues at that place; New resets the entry point.
- Several menu items did nothing. All of them now act.
- The app crashed or lost the cursor when playback scrolled a long score.
- New, Open and Exit ask before discarding unsaved work.
- Dialogs opened a second time no longer trigger their earlier, closed copies.

### Fixed — lost data
- **Saving a piano score dropped the whole left hand.** `.enscore` and MusicXML now keep every
  staff, plus slurs, ties, dynamics, hairpins, lyrics, articulations, fingering, barlines,
  tempo marks, and clef, key and meter changes.
- `.enscore` also keeps subtitle, lyricist, arranger, notes, page size, mixer and annotations.
- A leftover temporary file no longer makes every later save fail.
- File ▸ Open failed for MusicXML and MIDI files, although the dialog offered them.
- MIDI import drifted out of time, split chords, and ignored rests, tempo and meter.

### Fixed — layout, playback, export, analysis
- Layout rewritten: staves aligned in shared columns, real pages, stems meeting beams.
- Tied notes sound as one note; overlapping notes no longer produce invalid MIDI.
- Count-in no longer shifts the cursor; tempo, loop and mixer changes apply while playing.
- With no MIDI device, playback runs silently to its end instead of hanging.
- SVG export writes every page, black on white; PNG export has the right resolution.
- Chord names report the true bass note; key changes persist; fingering follows bar order.
- Restoring a version from Git History changes only that score and stays on the branch.
- Android: missing service registration (startup crash) and opened scores never being shown.
  **Not built or run**: this needs the Android workload.

### Added
- Tie command, clicking two notes to slur, add/insert/delete measures, key, meter and clef menus.
- In-app manual; compressed MusicXML (`.mxl`) import; messages saying what an import left out.
- `SymphoniaLegato.Desktop.Tests`, `tools/bump_header.py`; 201 tests in total (was 139).

### Changed (2026-12-22)
- Internal development notes are no longer part of the public repository.

### Security (2026-09-16 — private data purged from public history)
- **`claude_memory/` leaked private cross-project data**, already committed
  and pushed to the public GitHub remote — see `docs/BUGS.md` for the
  full root cause. Purged from every commit via `git-filter-repo`, force-
  pushed, and added `claude_memory/` to `.gitignore` so it can't be
  re-tracked by accident. Documented the standing deviation from the
  user's global CLAUDE.md memory-mirror rule in this project's own
  `CLAUDE.md`.
- **5 files still had `Company: Parlee Conseiller, Inc.`** in their branding
  headers instead of this project's agreed `N/A (personal open-source
  project, MIT licensed)` — missed during Tier 3 work. Fixed:
  `App.axaml.cs`, `Converters/EnumEqualsConverter.cs`, `MainWindow.axaml.cs`,
  `ScoreToMidiConverterTests.cs`, `technical_memory/technical_memory.ipynb`.

### Fixed (2026-09-15 — documentation audit after Tier 3)
- **Project-wide version was stuck at 3.0.0** despite Tier 0 through Tier 3
  all adding new files (no new folders) — per the versioning policy each of
  those should have bumped it. Caught up in one bump: every `.csproj` and
  `README.md` now read **3.1.0**; `CLAUDE.md`'s own "Project version" line
  was separately stale at 2.0.0 (predating even the 3.0.0 bump) — fixed too.
- **Stale test counts** in `README.md` (still said "104 tests", the
  pre-session count) and `docs/operations_guide.html` (said "117") — both
  now say 139. Also fixed `docs/operations_guide.html`'s and the Desktop
  module's "Theme (Dark / High Contrast)" configuration rows to include
  Light, and `Themes/SymphoniaTheme.axaml` / `HighContrastTheme.axaml`
  references in `src/Apps/SymphoniaLegato.Desktop/module.md` and
  `src/Core/SymphoniaLegato.PlaybackEngine/module.md` /
  `docs/operations_guide.html` to mention `LightTheme.axaml` and the new
  count-in behaviour respectively.
- **README's feature list overclaimed tuplets/ties as fully supported** —
  corrected to match `docs/KNOWN_ISSUES.md` (ties are modelled but
  entry/playback support is partial; tuplets aren't wired up at all).
- **`docs/CONFIGURATION.md`'s Theme row** still said "Dark / High Contrast",
  missed by the earlier pass above — now says "Dark / Light / High Contrast".
- **`docs/API_REFERENCE.md` was missing two Tier 3 API additions**:
  `ScoreEditor.Transpose(int semitones)` and `ScoreToMidiConverter`'s
  `includeCountIn` parameter / `ComputeCountInDuration(Score)` — both added.

### Added (2026-09-15 — TODO.md Tier 3: theme, shortcuts, transpose, count-in, MusicXML tests)
- **Light theme** — `Themes/LightTheme.axaml`, plus a proper `AppTheme` enum
  (Dark/Light/HighContrast) replacing the old boolean high-contrast toggle.
  `View ▸ Theme` submenu for direct selection; the toolbar button now cycles
  through all three. Persists via `AppSettingsService`.
- **Keyboard Shortcuts dialog** (`Help ▸ Keyboard Shortcuts`) — every entry
  cross-checked against actual `Command` bindings and `MainWindow.OnKeyDown`
  rather than copied from `InputGesture` labels, which caught a real bug (see
  Fixed, below). `docs/USER_MANUAL.md`'s hand-maintained shortcut table was
  replaced with a pointer to this dialog so the two can't drift apart.
- **Transpose** (`Score ▸ Transpose`) — shifts the whole score up/down a
  semitone or an octave (chromatic). Undo restores each note's exact original
  spelling from a snapshot, not by re-deriving it from the MIDI number (which
  would have silently turned flats into sharps).
- **Sample-accurate count-in** — `ScoreToMidiConverter.Convert(includeCountIn:
  true)` now bakes a one-bar click prefix directly into the MIDI file (every
  other track shifted later by exactly one bar) instead of firing clicks from
  a `Task.Delay` loop subject to OS timer jitter. `MidiPlaybackEngine`
  compensates a "play from here" seek target by the same amount so it still
  lands on the right note.
- **MusicXML round-trip fidelity tests** — 9 new tests
  (`tests/SymphoniaLegato.Integration.Tests/MusicXmlRoundTripTests.cs`)
  covering what survives a round trip today (title/composer, time/key
  signature, pitch/duration/dots/rests/chords) plus two permanent
  characterization tests documenting real gaps found while writing them (see
  Fixed and Known limitations, below).

### Fixed (2026-09-15 — found while building Tier 3)
- **MusicXML import silently dropped dotted-note dots.** The exporter wrote
  `<dot/>` correctly; the importer never read it (or `<type>`), reconstructing
  duration purely by guessing the closest plain value from the raw tick
  count. Now reads `<type>`/`<dot>` directly instead of guessing.
- **The "Loop" menu item showed `Ctrl+L` with nothing bound to it at all** —
  not even reachable from `MainWindow.OnKeyDown`, which returns early on any
  Ctrl-modified key. Looping itself worked fine via the toolbar's Loop
  toggle. Added `PlaybackViewModel.ToggleLoopCommand`, changed the shortcut
  to bare `L` (consistent with Space/Escape, the other unmodified transport
  keys).

### Known limitations found this pass (real feature work, not fixed here)
- **MusicXML export drops every staff but the first** — exporting a piano
  score keeps only the treble clef; the entire bass clef vanishes with no
  warning. Data loss, not a stylistic gap — see `docs/BUGS.md` and
  `docs/TODO.md` for why this was scoped out of a "write tests" pass.
- **MusicXML export writes no notation markup** — slurs, hairpins, dynamics,
  lyrics, articulations, and ties are silently dropped. Lower priority than
  the missing-staff bug above.

### Fixed (2026-09-15 — grand-staff measure width bug, user-reported with screenshot)
- **A measure's width was computed from only the treble staff**, ignoring
  every other staff. On a grand staff, a measure where the bass clef had
  more/shorter notes than the treble rendered with the bass notes squeezed
  together while other measures looked fine — the shared column width was
  sized for the sparser staff. `LayoutEngine.EstimateMeasureWidth` now takes
  the max note-content width across every staff at that measure. Added
  `tests/SymphoniaLegato.Integration.Tests/LayoutEngineTests.cs`, confirmed
  to fail against the pre-fix code (busy measure came out narrower than a
  simple one) before verifying the fix inverts it correctly.

### Added (2026-09-15 — TODO.md Tier 2: mixer, settings persistence, chord entry)
- **Mixer → playback actually connected.** Volume/Pan/Mute/Solo changes in the
  mixer panel now write straight back into the `Staff` (so the next Play
  reflects them, even if the change was made while stopped) via a new
  `ScoreEditor.MarkDirty()` — deliberately outside the undo/redo command
  system, the same treatment `Zoom` already gets, since these are continuous
  mixing controls rather than discrete notation edits. `ScoreToMidiConverter`
  now also honours `IsSolo` (previously never read at all): soloing any staff
  mutes every other staff for that playback.
- **Settings actually persist** — new `AppSettingsService`
  (`%AppData%\SymphoniaLegato\settings.json`): theme, MIDI output device,
  cloud sync folder, and the last 10 recent files all survive a restart now.
  Deliberately excludes the Claude API key (stays session-only — see
  `docs/AUTHENTICATION.md`) and the SoundFont path (not wired to a real synth
  yet, so persisting it would imply a working feature that doesn't exist).
- **`File ▸ Recent Files` menu** — capped at 10, newest first, stale
  (deleted/moved) entries pruned automatically.
- **Chord entry** — Shift+A…G stacks a pitch onto the currently selected note
  instead of creating a new one (`AddChordPitchCommand`), with undo/redo
  support. Octave chosen nearest the note's own root pitch. No-op on a rest
  or an exact-duplicate pitch.

### Fixed (2026-09-15 — found while wiring settings persistence)
- **MIDI output device selection never actually worked.** Choosing a
  different device in MIDI/Audio Settings and clicking Apply did nothing —
  playback was hardcoded to the first device on the system
  (`OutputDevice.GetByIndex(0)`). Added `IPlaybackEngine.SetOutputDevice
  (string?)`; the Settings dialog now actually changes what plays, and the
  choice persists.

### Added (2026-09-15 — full standards compliance: headers, scaffold, docs)
- **Branding headers on all 140 pre-existing source files** (116 `.cs` + 24
  `.axaml`) — File/Description/Author/Company/Date/Last edit date/Version,
  with `Date` pulled from each file's actual first-commit date via
  `git log --follow`, and `Description` drawn from each type's existing XML
  doc summary where one existed.
- **Baseline folder scaffold** — `.github/`, `.vscode/`, `.devcontainer/`,
  `scripts/`, `tools/`, `config/`, `database/`, `infrastructure/`,
  `integrations/`, `assets/`, `public/`, `artifacts/`, `templates/`,
  `samples/`, `localization/`, `security/`, `licenses/`, `tmp/` — each with a
  `.gitkeep` placeholder.
- **Project version bumped to 3.0.0** (README.md + every `.csproj`) — new
  folders added again this pass. Also found `SymphoniaLegato.AIEngine.csproj`
  had no `<Version>` element at all (every sibling project has one) — added it.
- **19 previously-missing standard docs**: `API.md`, `WEBHOOKS.md`,
  `INTEGRATIONS.md`, `AUTHENTICATION.md`, `DEBUGGING.md`,
  `TROUBLESHOOTING.md`, `OPERATIONS.md`, `RUNBOOK.md`, `DEPENDENCIES.md`,
  `PERFORMANCE.md`, `DATABASE.md`, `DATA_MODEL.md`, `KNOWN_ISSUES.md`,
  `FAQ.md`, `CREDITS.md`, `AUTHORS.md`, `STYLE_GUIDE.md`,
  `CONFIGURATION.md`, `DEVELOPMENT.md`. `docs/` now has all 27 standard
  files plus the project's own extras (`ANDROID.md`, `API_REFERENCE.md`,
  `PLUGIN_SDK.md`, `UI_GUIDELINES.md`, `USER_MANUAL.md`, `BUGFIXES.md`).

### Fixed (2026-09-15 — repo hygiene found while adding the scaffold)
- **`.gitignore`'s `.vscode/` exceptions were silently non-functional** — the
  blanket pattern used a trailing slash (directory-level exclude), which
  prevents git from ever re-including files below it, so the existing
  `!.vscode/settings.json`-style lines never worked. Changed to `.vscode/*`.
- **`artifacts/` was blanket-gitignored** as generic "build output" boilerplate,
  which would have silently swallowed the tracked Jupyter-notebook artifacts
  directory required by `CLAUDE.md`. Removed that line (real build output
  already goes to `bin/`/`obj/`, which stay ignored).
- **Dead dependency found**: `Microsoft.Data.Sqlite` is referenced in
  `SymphoniaLegato.Desktop.csproj` but never used anywhere in the codebase —
  flagged in `docs/DEPENDENCIES.md` and `docs/BUGS.md`, not removed (a code
  change, out of scope for a docs pass).

### Added (2026-09-15 — repo-standards compliance pass)
- **`docs/BUGS.md`** — the authoritative `[Internal]/[External]`-tagged bug log;
  `docs/BUGFIXES.md` stays as the fuller narrative write-ups.
- **`.assetignore`** at the repo root, alongside `.gitignore`.
- **`module.md`** in all 12 module directories (`src/Core/*`, `src/Apps/*`),
  each documenting purpose, dependency position, and key files.
- **`docs/operations_guide.html` + `docs/executive_overview.html`** — at the
  project root and inside every one of the 12 modules (26 HTML files total),
  offline-friendly, print/PDF/Word-exportable, no external dependencies.
- **Project version bumped to 2.0.0** (README.md + every `.csproj`) — new
  folders were added across the repo this pass (12 module `docs/` folders,
  `technical_memory/`, `claude_memory/`), which is a major bump per the
  project's versioning policy.

### Added (2026-09-15 — TODO.md Tier 0/1 triage)
- **MIDI export actually writes a `.mid` file.** `File ▸ Export ▸ MIDI...` was
  wired to a "use playback controls" status-message stub with nothing behind it;
  it now converts the current score via `ScoreToMidiConverter` and writes it
  through the save-file picker, same pattern as PNG/PDF/SVG/MusicXML export.
- **Real tests for `SymphoniaLegato.PlaybackEngine.Tests`.** The project was wired
  into the solution but contained zero test files — it silently contributed 0 of
  the "111 tests" milestone claimed in `CLAUDE.md`. Added 6 tests covering
  `ScoreToMidiConverter`: tick conversion, tempo, GM percussion channel
  reservation, chord-note simultaneity, and metronome click generation.

### Fixed (2026-09-15)
- **Duration toolbar radio buttons didn't reflect keyboard duration changes.**
  Pressing `1`–`6` updated `SelectedDuration` but the toolbar's radio-button
  highlight never moved because `IsChecked` wasn't bound to it. Added
  `EnumEqualsConverter` and bound each duration `RadioButton.IsChecked` to
  `SelectedDuration.Value` so the toolbar now tracks both mouse and keyboard entry.

### Repo hygiene (2026-09-15)
- Removed `msbuild.binlog` and the stale `run_err*.txt` / `run_out*.txt` debug
  artifacts from git (untracked + deleted); added `*.binlog`, `run_out*.txt`,
  `run_err*.txt` to `.gitignore`. `run_err.txt` was a startup-crash log from
  before commit `3d64da4` (invalid `InputGesture="Plus"`) that `docs/BUGFIXES.md`
  already flagged as stale — the app builds, tests, and launches cleanly today.

### Added (2026-06-29 — playback cursor, note flow & extras)
- **Playback indicator** — a moving cursor sweeps the sheet during playback: a
  vertical line at the current beat, a translucent band over the active measure,
  and a highlight on the note(s) currently sounding. The view auto-scrolls to
  follow it.
- **Live transport** — the engine now reports position on a timer, so the time
  display and measure/beat counters update during playback.
- **Audible note preview** — entering a note (clicking the staff) now plays it.
- **Load Demo Score** (File menu) — loads "Ode to Joy" across 8 bars so you can
  immediately hear playback, see the cursor, and see multi-line wrapping.
- **Play from a note** — click any note to start playback from that point.
- **Audible metronome** — a per-beat click during playback (🥁 toggle) plus an
  optional **one-bar count-in** (⏱ toggle) before playback starts. The per-beat
  click is **baked into the MIDI** (sample-accurate, no timer jitter).
- **Keyboard note entry** — type `A`–`G` to place notes (octave nearest the
  previous note, key-signature aware, flowing across bars); `1`–`6` durations,
  `R` rest, `.` dot, `Delete` remove, `Space` play/pause, `Esc` stop.
- Added a forward-looking backlog at **`docs/TODO.md`**.

### Fixed (2026-06-29 — pitch round-trip)
- **Click-entered notes played the wrong pitch.** `StaffPositionCalculator.FromStaffPosition`
  was not the inverse of `Calculate` (off by a diatonic step and an octave), so a note
  clicked on the treble bottom line stored as F5 instead of E4. Fixed and covered by a
  round-trip test. (Notes drew correctly but sounded wrong.)

### Fixed (2026-06-29 — note flow)
- **Notes no longer overflow/overlap past the bar line.** Note entry now flows
  across measures: when a measure is full the note goes to the next one, creating
  new measures (and therefore new systems/lines) as needed. The layout also
  defensively compresses any over-full measure so notes can never spill past the
  closing bar line.

### Fixed (2026-06-28 — rendering & playback pass; see `docs/BUGFIXES.md`)
- **Score canvas was invisible** — the page rendered dark-grey on a dark editor
  background. The sheet is now white paper with black ink (Encore-style), with a
  page border and drop shadow.
- **No sound on Play** — the score was never loaded into the MIDI engine. Play
  now rebuilds MIDI from the live score, so entered notes are heard.
- **Piano keyboard preview was silent** until the first Play — the output device
  is now opened lazily and shared with note preview.
- **Mixer panel was empty** — it is now populated from the loaded score.
- **Zoom buttons/menu did nothing** — they now drive the score's zoom (layout
  recompute), and the canvas re-measures so scrollbars update.
- **Tempo was ignored** — playback now emits a `SetTempoEvent` from the score's
  `InitialTempo`.

### Added
- Core domain model: Pitch, Duration, Note, Measure, Staff, Score, Part
- ScoreEditor with full undo/redo command stack
- MusicXML 4.0 import and export
- .enscore file format (ZIP + MusicXML + JSON)
- MIDI playback engine (DryWetMidi)
- Layout engine with automatic measure distribution
- Avalonia desktop app shell (main window, menus, toolbar)
- Score canvas rendered directly with Avalonia `DrawingContext` (Skia-backed; no SkiaSharp package)
- Virtual piano keyboard control
- Mixer panel (per-staff volume, pan, mute, solo)
- Note input toolbar (duration, dot, rest)
- Symphonia dark theme
- Plugin host skeleton
- Git integration (LibGit2Sharp)
- xUnit test suite (PitchTests, DurationTests, ScoreTests, ScoreEditorTests)

---

## [0.1.1] - 2026-12-10
- Paths updated after the dev tree moved from `H:\DEV` to `I:\DEV` (grouped by owner): documentation and comments now name the new locations; no behavior change.

## [0.1.0] — 2026-06-01

Initial project scaffold.
