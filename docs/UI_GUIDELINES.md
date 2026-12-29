# UI Guidelines

## Design Principles

1. **Piano-first** — Grand Staff is the default and primary view.
2. **Score over chrome** — Maximise canvas area; minimise toolbar clutter.
   One row of file and playback tools on top; what writes music sits above the piano keys, where the hands are;
   everything used less often is in a drawer; a clicked note brings its own tools (note card).
   **Show notation, not words**: buttons that write a symbol show that symbol (`TilePictures`, drawn by `Engraving`).
3. **Responsive** — Panels dock and collapse; zoom from 25% to 800%.
4. **Fast** — Layout computes < 50ms; no jank during note entry.
5. **Accessible** — Full keyboard navigation, screen reader labels, colorblind modes.

---

## Colour Palette (Dark Theme)

| Token | Hex | Usage |
|---|---|---|
| `SurfaceBackground` | `#1A1918` | Window background |
| `EditorBackground` | `#211F1E` | Score canvas background |
| `PanelBackground` | `#262422` | Side panels (Mixer, Properties) |
| `ToolbarBackground` | `#2C2A28` | Toolbars |
| `MenuBackground` | `#262422` | Menus |
| `StatusBarBackground` | `#1A1918` | Status bar |
| `CardBackground` | `#383532` | Cards within panels |
| `ForegroundColor` | `#EAE5DB` | Primary text |
| `ForegroundDimColor` | `#B3AB9D` | Secondary / dim text |
| `AccentColor` | `#D3A94F` | Active state, buttons |
| `SelectionColor` | `#5A4A26` | Selected note, active item |
| `BorderBrush` | `#45413D` | Dividers, borders |
| `FeltColor` | `#8E2233` | The strip of felt above the piano keys |

Ebony, ivory and brass. The accent must never be blue or red: on the sheet those colours are the two hands.

---

## Score Rendering Colours

| Element | Dark | Light |
|---|---|---|
| Staff lines | `#A0A0A0` | `#404040` |
| Note heads | `#FFFFFF` | `#000000` |
| Right hand | `#6495ED` (cornflower) | `#1565C0` |
| Left hand | `#CD5C5C` (Indian red) | `#B71C1C` |
| Selection | `#6495EDAA` | `#1565C080` |
| Barlines | `#8C8C8C` | `#333333` |
| Ledger lines | `#8C8C8C` | `#555555` |

---

## Typography

- **Score font**: Bravura (SMuFL) or Leland (for notation glyphs)
- **UI font**: Inter (via Avalonia.Fonts.Inter)
- **Monospace**: JetBrains Mono (for settings/git history)

---

## Layout

- **Main toolbar**: one row at 1400 px, two at 900 px
- **Pen tray**: the same, centred above the piano; stays when the piano is hidden
- **Piano keyboard height**: 141px (collapsible), with a 4px felt strip
- **Side panel width**: 300px, one panel at a time
- **Status bar height**: 28px, with the zoom

---

## Accessibility

- All interactive controls must have `ToolTip.Tip`.
- Use `AutomationProperties.Name` on custom controls.
- Keyboard: Tab order follows visual reading order (left-to-right, top-to-bottom).
- Contrast ratio ≥ 4.5:1 (WCAG AA) for all text.
- Colorblind mode: replace hand colours with patterns or symbols.
