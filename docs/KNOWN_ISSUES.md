# Known Issues

User-facing gaps and limitations, as of 2026-12-28. This is the
"what doesn't work yet" list for someone using the app; `docs/TODO.md` is the
matching developer-facing backlog (same items, framed as work to do rather
than limitations to expect). `docs/BUGS.md` is for actual defects (something
that misbehaves), not missing features.

## Editing

- No drag-to-edit, cut/copy/paste or multi-note selection, so Transpose works only on the
  whole score.
- One voice per staff, and no grace notes. Tuplets cannot contain other tuplets.

## Playback

- No SoundFont (.sf2) playback: the picker is not wired to a synth, and the system's MIDI
  device is used.
- Tempo markings written inside the score are shown but do not change the playback speed.
- Un-muting a staff that was already muted when Play was pressed is heard from the next Play.

## Notation rendering

- Unicode glyphs rather than a real music font (SMuFL/Bravura): readable, not engraving quality.
- No cross-staff beaming.

## Import/export

- Files from other programs are simplified to what the editor can hold: extra voices that do
  not line up and grace notes are left out, and incomplete or nested tuplets are rounded. The status bar says so.
- Triplets in MIDI files are fitted to plain note values.
- MIDI drum tracks are left out.

## App / UX

- No autosave or crash recovery.
- The Android app is a viewer, not an editor. Its latest fixes have not been built or run.

For the developer-facing version of this list (with file pointers and
priority tiering), see `docs/TODO.md`.
