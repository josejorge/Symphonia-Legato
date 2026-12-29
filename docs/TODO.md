# TODO / Backlog — Symphonia Legato

`ROADMAP.md` tracks *completed* phases; **this file is the forward-looking backlog**
of features and fixes not yet done. Rough priority, top = sooner. Check items off
and move notable completions into `CHANGELOG.md`.

## Known limitations / tech debt
- [x] **Mixer → playback not connected.** Fixed 2026-09-15: `MixerChannelViewModel`
      now writes Volume/Pan/IsMuted/IsSolo straight back into the `Staff` (bypassing
      undo/redo — a continuous mixing control, not a discrete notation edit, same
      treatment `Zoom` already got), and `ScoreEditor.MarkDirty()` marks the score
      dirty for Save without pushing an undo entry. `ScoreToMidiConverter` now also
      honours `IsSolo` (previously never read at all — see "Solo/mute honoured"
      below, resolved by the same change).
- [x] **Duration toolbar doesn't reflect keyboard duration changes.** Fixed
      2026-09-15: added `EnumEqualsConverter`, bound each `RadioButton.IsChecked`
      to `SelectedDuration.Value`.
- [x] **Reported 2026-12-28, fixed in 4.1.0:** silent metronome, piano keys not writing notes, no
      visible note palette, no way to add a line, unreadable side panels, no application icon.
- [x] Change the length of an existing note (4.2.0).
- [x] Repeat signs, endings and bar lines in the palette, obeyed by playback (5.0.0).
- [ ] Button for tempo words (drawn and saved, but no way to add them).
- [ ] D.C., D.S., segno and coda jumps; repeats played more than twice can be loaded but not entered.
- [ ] Delete a single dynamic, hairpin or slur other than with Undo.
- [x] Tuplets in the model, entry and playback (5.2.0).
- [x] **Overlapping/chord NoteOff timing** — fixed 2026-12-28: events get absolute times and
      are sorted before being written.
- [ ] **On hold:** scan import through Audiveris, until installing it has been cleared.
- [ ] Build and run the Android app, fixed 2026-12-28 without the Android workload.
- [ ] Mid-score tempo markings should change the playback speed.
- [ ] `ClaudeAIEngine` names an older model; review it against the current API.
- [x] **`run_*.txt` / `msbuild.binlog`** stale debug artifacts in repo root —
      deleted 2026-09-15, added to `.gitignore`.
- [x] **`tests/SymphoniaLegato.PlaybackEngine.Tests` was an empty stub project**
      (found 2026-09-15). Added real coverage for `ScoreToMidiConverter` (tick
      conversion, tempo, percussion channel, chords, metronome). `MidiPlaybackEngine`
      itself still has no tests — it opens a real MIDI output device, so it needs
      a fake/abstraction over the device before it's unit-testable.
- [x] **`File ▸ Export ▸ MIDI...` was stubbed** — fixed 2026-09-15, now writes a
      real `.mid` via `ScoreToMidiConverter` (see "Import / export" below, which
      previously listed this as open).

## Editing
- [x] Chord entry (stack notes on one beat) — fixed 2026-09-15: Shift+letter
      (A–G) stacks a pitch onto the currently selected note instead of
      creating a new one (`AddChordPitchCommand`, `ScoreEditorViewModel.
      AddPitchToSelectedNote`). Octave chosen nearest the note's own root
      pitch. No-op on a rest or an exact-duplicate pitch. Click-based chord
      entry (Shift+click on the canvas) is not implemented — keyboard only
      for now; would need `ScoreCanvas`'s click routing to carry the Shift
      modifier through to the ViewModel.
- [ ] Drag a note vertically to change pitch; drag horizontally to move in time.
- [x] Cut / copy / paste of note ranges on one staff (4.2.0).
- [ ] Select and copy across both staves at once; copy dynamics and hairpins too.
- [x] Selection of multiple notes by Shift+click or keyboard (4.2.0).
- [ ] Selection by dragging a box; length, articulation and accidentals on several notes at once.
- [x] Tuplet entry (5.2.0).
- [ ] Tuplets inside tuplets; turning several selected notes into one tuplet.
- [ ] Insert vs. overwrite entry modes; caret-based step entry indicator.
- [x] Transpose whole score by semitones — fixed 2026-09-15: Score ▸ Transpose
      submenu (up/down a semitone or an octave), `TransposeScoreCommand`.
      Chromatic (via `Pitch.FromMidi`), not diatonic. **Selection-range
      transpose is still open** — there's no multi-note selection to
      transpose a range yet (see "Selection of multiple notes" above).

## Playback & audio
- [ ] **SoundFont (.sf2) playback** — the MIDI/Audio Settings dialog has a picker;
      wire an actual SF2 synth (e.g. via a soft-synth) instead of the GS Wavetable.
- [ ] Per-staff instrument change reflected live in playback.
- [ ] Loop region: choose the measures on the sheet. The engine stores the limits but does not obey them yet.
- [ ] Recognise triplets when opening MIDI files; they are fitted to plain note values now.
- [ ] MIDI piano as input for the learning mode and for writing notes (low priority).
- [x] Count-in is now sample-accurate — fixed 2026-09-15:
      `ScoreToMidiConverter.Convert(includeCountIn: true)` bakes a one-bar
      click prefix into the MIDI itself (shifting every other track later by
      exactly one bar) instead of firing clicks from a `Task.Delay` loop.
      `MidiPlaybackEngine` compensates any "play from here" seek target by
      the same amount. Removed the now-dead `PlayCountInAsync`/`SendClick`.
- [x] Solo/mute honoured in the rebuilt MIDI — fixed 2026-09-15 alongside the
      mixer→playback wiring (see "Known limitations / tech debt" above).
- [ ] Click-to-scrub the timeline; a visible transport/progress bar.

## Notation rendering
- [x] Real music font: Leland, a SMuFL font (5.0.0). Palette buttons still use drawn icons.
- [ ] Proper beam slanting and cross-staff beaming.
- [ ] Multi-voice (independent voices on one staff).
- [ ] Grace notes, tremolos, ornaments rendering.
- [ ] Rehearsal marks. (Repeat endings: done in 5.0.0.)

## Import / export
- [x] MusicXML round-trip fidelity tests — added 2026-09-15
      (`tests/SymphoniaLegato.Integration.Tests/MusicXmlRoundTripTests.cs`).
      Found and fixed one real bug along the way (dotted-note dots were
      silently dropped on import — see `docs/BUGS.md`). Also **found two
      bigger gaps than "add tests" implied**, scoped out of this pass as real
      feature work and documented with permanent characterization tests:
  - [x] Grand staff export and all markup — fixed 2026-12-28 (`FileFormatTests`).
- [x] MIDI export menu item is stubbed (`MainWindow.OnExportAsync` "midi" case) —
      wired 2026-09-15 to write a `.mid` via `ScoreToMidiConverter`.
- [x] MXL (compressed MusicXML) import — added 2026-12-28; tested with a generated file, not one from another program.

## UX / app
- [x] Settings actually persist (theme, MIDI device, sync folder, recent files) —
      fixed 2026-09-15 via a new `AppSettingsService` (`%AppData%\SymphoniaLegato\
      settings.json`). Deliberately does NOT persist the Claude API key (kept
      session-only, a security tradeoff — see `docs/AUTHENTICATION.md`) or the
      SoundFont path (not wired to a real synth yet, so persisting it would be
      misleading). Along the way, fixed a real bug: choosing a MIDI device in
      the Settings dialog never actually changed which device played — it was
      hardcoded to `OutputDevice.GetByIndex(0)`. Added `IPlaybackEngine.
      SetOutputDevice(string?)`. No unified `Edit → Preferences` dialog was
      built — settings remain split across the View menu / MIDI Settings /
      Sync Settings, `USER_MANUAL.md` corrected to describe that accurately.
      Consolidating into one dialog is still open if wanted.
- [x] Recent files menu — fixed 2026-09-15: `File → Recent Files` submenu,
      capped at 10, persisted, stale (deleted/moved) entries pruned on load.
- [ ] Autosave + crash recovery.
- [x] On-screen keyboard shortcut cheat-sheet — fixed 2026-09-15: Help ▸
      Keyboard Shortcuts, `ShortcutsViewModel`/`ShortcutsWindow`. Every entry
      was cross-checked against actual `Command` bindings and
      `MainWindow.OnKeyDown`, not just copied from `InputGesture` labels —
      one of which (`Ctrl+L` for Loop) turned out to be pure decoration with
      nothing behind it at all (see `docs/BUGS.md`); fixed alongside this.
- [x] Light theme — fixed 2026-09-15: `Themes/LightTheme.axaml` (mirrors
      `HighContrastTheme.axaml`'s structure), `AppTheme` enum
      (Dark/Light/HighContrast) replacing the old `IsHighContrast` bool,
      View ▸ Theme submenu + a toolbar cycle button.

## Long-term
- [ ] Real-time MIDI keyboard input (record from a connected MIDI device).
- [ ] Collaborative editing / cloud project sync beyond folder-based `ScoreSyncService`.
- [ ] Mobile (Android) feature parity for editing (currently viewer-focused).
