# User Manual — Symphonia Legato

*Created by Jose Jorge Hernandez*


## Getting Started

When you launch Symphonia Legato, a new empty piano score (Grand Staff, 4/4, C major) is created automatically.

To see the app in action immediately, choose **File → Load Demo Score** — it loads
"Ode to Joy" across several bars. Press **Play ▶** to hear it and watch the
playback cursor sweep the sheet.

---

## Note Entry

1. Select a **note length** in the pen tray, the row of buttons right above the piano keys: whole, half, quarter, eighth, 16th, 32nd.
2. Optionally enable the **dot** button (·) for dotted notes.
3. Click on a **staff position** to enter the note at that pitch — you'll **hear the
   note** as you enter it.
4. To enter a **rest**, click the rest button first, then click the staff.

The **highlighted measure** is where notes typed on the keyboard or played on the piano keys go.
Click a note to continue after it, or use Alt+Up / Alt+Down to change staff.

### Tools beside a note

Click a note that is already written and a small **card** opens beside it: sharp, flat, natural, staccato, tenuto,
accent, marcato, fermata, tie, slur and delete. They act on that note at once. A lit button is a mark the note has;
click it again to remove it. The card closes when you go on writing, click elsewhere or press Escape.

### Drawers: marks, clefs, keys, times, repeats

Three buttons in the pen tray open a drawer in which every mark is shown as it looks on paper. A drawer stays open
until you click outside it, so you can pick several marks.

- **Expression**: touch and ornaments for the selected note, loudness (*ppp* to *fff*, *sfz*), crescendo and diminuendo.
- **Signs**: clef, key and time signature from the current measure on.
- **Repeats**: repeat signs, first and second endings, and bar lines.

### Triplets and other groups

1. Choose the length of the group's notes, e.g. eighth.
2. Press the **3** button in the pen tray, or Ctrl+3.
3. Enter the notes. The first one creates the whole triplet with rests, and the next two replace the rests.
4. Further notes start new triplets. Press **3** or Ctrl+3 again to go back to normal notes.

The small arrow beside the button offers groups of 2, 4, 5, 6 and 7 notes (Ctrl+2, Ctrl+4 to Ctrl+7).
Groups of 2 and 4 fill the time of three notes, for music in 6/8 and similar.

- A click above or below a rest of a triplet replaces that rest.
- Deleting a note leaves a rest. When the last note is deleted, the triplet goes too.
- In selection mode (N), the button turns the selected note into a triplet of the same total length,
  or a triplet back into one note.
- Copying part of a triplet copies its whole rhythm, with rests for the notes you did not select.

### Two voices on one staff

Use a second voice when one hand plays two things at once, such as a melody over long held notes.

1. Enter the upper line as usual. It is voice **1**.
2. Click a note in the measure where the lower line begins, then press **2** beside "Voice" in the pen tray, or Alt+2.
3. Enter the lower line. It starts at the beginning of the measure and has its own rhythm.
   To begin later, click below the note of voice 1 where it should start, or enter rests first.
4. Press **1** or Alt+1 to go back to the upper line.

- Stems of voice 1 point up and those of voice 2 down, in every measure that uses both.
- Clicking a note changes to its voice, and ← / → stay in it.
- **Moving notes:** in selection mode (N), select notes and press the other voice's button. They keep their beat
  and replace what the other voice had there.

### Changing the length of a note

Click the note, then press **Q** (half as long) or **W** (twice as long), or use the Edit menu.
In selection mode (N), choosing a length or the dot in the pen tray also changes the selected note.

The other notes stay on their beat: a shorter note leaves a rest, a longer one replaces what follows.
A length that would cross the bar line is refused.

### Selecting, copying and pasting

1. Click the first note, then **Shift+click** the last one (or hold Shift and press ← / →).
   **Ctrl+A** selects the whole staff. A selection stays in one voice of one staff.
2. **Ctrl+C** copies, **Ctrl+X** cuts.
3. Click the note where the music should start, or move to an empty measure with Ctrl+→, and press
   **Ctrl+V**. Pasting **replaces** what is there; Ctrl+Z brings it back.

Pressing Ctrl+V again, or right after copying, continues after the notes that are selected.
Dynamics and hairpins are not copied.

### Adding lines and measures

- **New line** (Ctrl+Enter) adds a line of music under the last one.
- The two buttons beside it insert a measure after the current one, or delete the current one.
- **Score → Start or Join Line at Current Measure** moves a line break.

### Repeats, endings and bar lines

These buttons act on the current measure, or on all the measures your selected notes span, in both hands.
Press a button again to take the sign away.

- **Start repeat** and **End repeat** mark a section that is played twice. Without a start sign, the
  music goes back to the beginning or to the previous repeat.
- **1.** marks a first ending, played only the first time; it adds the end-repeat sign for you.
  **2.** marks the second ending, played instead the second time.
- **Bar ▾** sets a normal, double, final or dashed bar line after the measure.

Playback follows the repeats, and so does an exported MIDI file.

Notes **flow automatically across bar lines**: when a measure fills up, the next
note moves to the following measure, and new measures (and new lines/systems) are
created as needed. Notes never pile up or overlap inside one bar.

### Inserting, chords, ties and slurs

- Click **between two notes** to insert, if the measure has room.
- Click **above or below a note** to add that pitch as a chord.
- Turn entry mode off (pencil button) to select notes without adding any.
- **Tie**: select a note and press the tie button to join it to the next one.
- **Slur**: press the slur button, then click the first and last note.
- **Left / Right** move between notes; **Up / Down** change the selected pitch.

### Keyboard note entry

Type a **letter A–G** to place a note of that pitch. The octave is chosen to be
closest to the previous note (so stepwise melodies stay on the staff), the note
honours the current key signature, and notes flow across bar lines automatically.
Pick a duration first with the number keys.

### Keyboard Shortcuts

The full, current list lives in the app itself — **Help ▸ Keyboard Shortcuts**
(added 2026-09-15) — rather than being duplicated here where it can drift out
of sync. Every entry there is cross-checked against the actual code, not just
copied from menu labels; see `docs/BUGS.md` for a case where a menu label
(`Ctrl+L` for Loop) had turned out to be decorative with nothing behind it.

A few of the most-used ones: `A`–`G` enters a note, Shift+`A`–`G` adds a pitch
to the selected note (chord entry), `1`–`6` picks a duration, `Space` plays,
`Escape` stops.

---

## Playback

Use the **playback toolbar** (or Space/Escape) to control playback.

- **Play / Pause / Stop / Rewind**: standard transport controls.
- **Tempo multiplier**: drag the slider to speed up or slow down (25%–400%).
- **Loop** (↻ or L): play measures over and over. See "Practise a few measures".
- **Metronome** (🥁): when on, an audible click sounds on every beat during playback.
- **Count-in** (⏱): when on, one bar of clicks plays before playback starts.

### Practise a few measures

1. Click the first note, then Shift+click the last one.
2. Press **Loop** (or L). Their measures are shaded on the sheet.
3. Press Play, or **Wait for me** to go at your own pace.

The two boxes next to the button change the first and last measure, even while playing. With no notes selected, the loop
takes the measures you used last, or the whole piece. Slow it down with **Speed**; turn on **Count-in** to get a
bar of clicks before every round. Press Loop again to stop looping.

### Playback indicator

While playing, the sheet shows where you are:
- a **vertical cursor line** at the current beat,
- a **shaded band** over the measure being played, and
- the note(s) **currently sounding highlighted in blue**.

The view **scrolls automatically** to keep the cursor in view.

### Play from a specific note

**Click any note** to place the cursor there and arm playback — pressing **Play**
then starts from that note instead of the beginning. **Stop** or **Rewind**
returns to the top.

---

## Mixer

Click **View → Show Mixer** (or the mixer icon on the toolbar) to open the Mixer panel.

Each staff has:
- **Volume** (0–127)
- **Balance** (L = left, C = center, R = right)
- **Mute** — silence this staff
- **Solo** — hear only the staves marked Solo

---

## Piano Keyboard

The virtual keyboard at the bottom of the screen:
- **Click** a key to hear the note and write it in the highlighted measure, with the chosen length.
- **Shift+click** a key to add it to the selected note's chord.
- With note entry off (pencil button), keys only sound.
- Notes played during score playback are **highlighted** in green.
- Use **First octave** and **Octaves shown** to show more of the keyboard.

---

### Learning a piece

- **Learn** lights the keys while the sheet plays: **blue** for the right hand, **red** for the left. Pale
  keys come next. A number is the finger to use, if the score has one. Use the Speed slider to slow down.
- **Wait for me** stops the clock: the music moves on only when you have pressed all the lit keys. Chords
  can be pressed one key at a time. A wrong key turns orange. Press Play to go back to normal playback.
- The list beside the buttons chooses both hands or just one. With one hand, the app plays the other in
  "Wait for me".
- Click a note on the sheet first to start from there.

While **Learn** is on, the piano keys do not change your music. Both are also in the **Playback** menu.

---

## File Formats

### Saving

`File → Save` saves in **.enscore** format (ZIP with MusicXML inside).

### Exporting

`File → Export` supports:
- **MusicXML** — for use in other notation software
- **MIDI** — for use in DAWs
- **PDF** — for printing
- **PNG** / **SVG** — for embedding in documents

### Importing

`File → Open` accepts:
- `.enscore` (native format)
- `.musicxml` / `.xml` / `.mxl` (MusicXML)
- `.mid` / `.midi` (MIDI)

If something in a file cannot be represented, the status bar says what was left out.

---

## Grand Staff (Piano)

The default piano score shows a **treble + bass clef** grand staff. Notes entered on one staff are independent of the other. Use the **Hand coloring** toggle to colour right-hand notes blue and left-hand notes red.

---

## Transpose

`Score → Transpose` shifts every note in the score up or down a semitone or
an octave (chromatic transposition — added 2026-09-15). It applies to the
**whole score** — there's no way to select just a range of notes yet, so
transposing a single passage isn't possible today (see `docs/KNOWN_ISSUES.md`).
Undo restores the exact original spelling of every note, including flats.

---

## Version Control

If your score is inside a git repository, Symphonia Legato tracks changes automatically. Go to **Score → Git History** to browse previous versions and restore any saved state.

---

## Settings

There is no single unified Preferences dialog yet — settings are split across
a few menus, each of which now **persists across restarts** (as of
2026-09-15; previously everything reset every launch):

- **Theme**: `View → Theme` picks Dark / Light / High Contrast (all three are
  real as of 2026-09-15). The toolbar's theme button cycles through them.
- **MIDI Output**: `Playback → MIDI / Audio Settings...` — pick your device,
  click Apply. The selection now actually takes effect (previously the app
  always used the first device no matter what was selected).
- **SoundFont**: same dialog has a `.sf2` picker, but it isn't wired to an
  actual synth yet — selecting one has no audible effect (see
  `docs/KNOWN_ISSUES.md`). Not persisted, since persisting a setting that
  does nothing would be misleading.
- **Cloud sync folder**: `Sync → Cloud Sync Settings...`.
- **Recent Files**: `File → Recent Files` — the last 10 files you opened or
  saved, newest first; stale entries (deleted/moved files) are dropped
  automatically.
- **Score font / Autosave interval**: not implemented — see
  `docs/KNOWN_ISSUES.md` and `docs/TODO.md`.
