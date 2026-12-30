# hypr Cursor roadmap

## 3.6 · Windows gestures and smoother motion

- Preview the middle-click ring, Ctrl + wheel, shortcut drags, Win+Shift+S, Win+V and media keys under [Windows interactions](guide.md#windows-interactions). Volume feedback stays open through the keyboard repeat delay.
- Press Enter on the dot, a link, the text caret or the typing indicator. Enable Live halo for a softer response to movement.
- Reuse the current image between redraws, keep overlapping click waves in order and track slow frames under [Diagnostics](guide.md#diagnostics).
- Carry momentum into scroll reversals, held controls, and drag releases. Match pen tangents to drag length and give fine numeric adjustments more resistance.
- Use the compact settings window or [turn off individual effects per app](guide.md#app-profiles) while keeping global settings.

## 3.5 · Motion and transitions

- Carry typing into Cut, then Paste, without stopping the beads at each shortcut. Keep the orbit moving when Windows switches between Busy and Working in background.
- Preserve the visible shapes through rapid changes in selection, zoom, scrolling, dragging and browser commands.
- Mark Premiere Pro audio fades and transition edges with a rounded diamond. Keep the center of the edit distinct.
- Adjust follow delay for secondary elements while keeping the click position fixed.

## 3.4 · Smart Interactions · Included in 3.5

- Move a small bead left or right for the two side buttons. Show changes to the keyboard language and Caps Lock alongside the cursor.
- Carry the selection handles through copy and paste, and move the cut bead directly into paste.
- Ease the rebound during fast clicks. Give drag badges, volume arcs and input indicators their own momentum while keeping the click point fixed.

## 3.1 · Fluid Motion

- Carry the visible shape and its momentum through interrupted transitions. Adapt the rebound to speed and repeated switches.
- Link overlapping click waves and bring the loading indicator back into the dot.
- Inspect [the last ten seconds of cursor motion](guide.md#cursor-replay) at reduced speed or frame by frame. Recording is opt-in and local.

## 3.2 · Interactions · Included in 3.3

- Select all opens a pair of connected handles from the dot or caret. Find turns the current shape into a compact magnifier.
- Preview and toggle keyboard effects, Ctrl-drag and volume feedback under **Effects**.
- Adobe numeric controls distinguish fine adjustments from fast sweeps. After Effects also responds to Ctrl and Shift.

## 3.3 · Settings and diagnostics

- Group effects by mouse, keyboard and app. Loop individual left, right and middle clicks, a long press or a drag release.
- Inspect [cursor performance](guide.md#diagnostics) on demand. See the 30-second FPS history, average update interval, display refresh rate, CPU usage and memory.

## 3.0 · Interactive Update

- [App profiles](guide.md#app-profiles) switch presets as the pointer moves between apps. Exclusions take priority. Exported presets omit app assignments.
- [Selecting text](guide.md#selecting-text) compresses the caret until you release the mouse button.
- [Save and window movement](guide.md#save-and-window-movement) give visual feedback when you press Ctrl+S or pick up and release a window.
- [After Effects and Premiere Pro](guide.md#after-effects-and-premiere-pro) show the direction of a rotation, pen drag or timeline edit. The Zoom tool has a magnifier, while wheel zoom briefly changes the dot.
- The [built-in updater](guide.md#updates) checks GitHub for stable releases. You choose when to download and install a new version.

## Later ideas

These are design directions. Release dates and default settings are open.

### Interactions

- **Switch apps** — briefly split the dot horizontally on Alt+Tab.

### Personalization

- Share presets as `.hyprcursor` files. Validate and preview a preset before applying it.
- Edit gradients and the distribution of accent color.

### App and diagnostics

- Compare two presets side by side along the same pointer path.
