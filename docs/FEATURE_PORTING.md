<!--
File: FEATURE_PORTING.md
Description: What Symphonia Legato can take from MuseScore Studio and Audiveris, under which licence, and in what order.
Author: Jose-Jorge HERNANDEZ
Company: N/A (personal open-source project, MIT licensed)
Date: 2026-12-28
Last edit date: 2026-12-28
Version: 1.2.1
-->
# Features worth taking from MuseScore and Audiveris

Based on the source of MuseScore Studio (`809efa4aae`) and Audiveris (`7a36078e7`), both read on 2026-12-28.

## What the licences allow

| Source | Licence | What we may do |
|---|---|---|
| MuseScore code (C++/Qt) | GPLv3 | **Not copy or translate it.** That would put Symphonia Legato, which is MIT, under the GPL. Building the same feature from its visible behaviour and from public standards is fine. |
| Audiveris code (Java) | AGPLv3 | **Not copy or translate it.** Running it as a separate program the user installs is the usual way to keep the two apart. |
| Leland and Bravura music fonts | SIL Open Font License | Bundle them unmodified, with their licence file. |
| MS Basic and FluidR3Mono sounds | MIT | Bundle them, with their notices. |
| SMuFL symbol tables | W3C community specification | Follow the standard; check the terms before bundling the files. |

This is a developer's reading, not legal advice.

## Recommended order

| # | Feature | From | Route | Size |
|---|---|---|---|---|
| 1 | ✅ (5.0.0) Professional music symbols (clefs, noteheads, rests, flags, accidentals) | MuseScore's Leland font, 89 KB | Bundle the font; replace the hand-drawn shapes on screen and in PNG, PDF and SVG | Medium |
| 2 | ✅ (5.0.0, except tempo words) Repeat signs, first/second endings, double bars, tempo words; repeats obeyed in playback | MuseScore | Write our own. The model, drawing and file format already have bar lines; the palette and playback do not | Medium |
| 3 | ⏸ On hold. **Import a scanned or PDF score** | Audiveris | Call an installed Audiveris in batch mode (`-batch -export -output`), then open the MusicXML it writes | Medium |
| 4 | ✅ (5.2.0) Tuplets | MuseScore | Write our own. Touches the duration model, entry, layout, playback and files | Large |
| 5 | Better sounds | MuseScore's MS Basic, 51 MB | Needs a C# SoundFont player. The file is in the compressed `.sf3` format, so check the player reads it, or convert it | Medium |
| 6 | Two voices on one staff | MuseScore | Write our own; the largest change to the model | Large |
| 7 | Score templates, separate parts, chord symbols, lyrics entry | MuseScore | Write our own, one at a time | Medium each |

## Notes on scan import

- Audiveris reads **printed** scores only, not handwriting, and its authors say full accuracy is out of
  reach for many scores. The result needs proof-reading.
- The current source needs Java 25. The user would install Audiveris separately; we would not ship it.
- Scan import comes third because saving old paper scores is what the project is for. Its music can
  have several voices on one staff, which we cannot represent yet; item 6 will improve the result.
- **On hold since 2026-12-28** until installing Audiveris has been cleared. There is no official portable
  download, but the Windows installer includes Java and can be unpacked instead of run.
- Not tried yet: neither Audiveris nor Java is installed on the development machine.

## Not worth porting

MuseScore's plug-in hosting, video export, tablature, braille and its older file formats (Capella,
Guitar Pro, Overture and others): a lot of work, little use for a light piano editor.
