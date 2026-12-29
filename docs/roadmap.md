# hypr Cursor roadmap

## 3.1 · Fluid Motion

- Carry the visible shape and its momentum through interrupted transitions. Adapt the rebound to speed and repeated switches.
- Link overlapping click waves and bring the loading indicator back into the dot.
- Inspect [the last ten seconds of cursor motion](guide.md#cursor-replay) at reduced speed or frame by frame. Recording is opt-in and local.

## 3.2 · Interactions

- Explore a two-bead Ctrl+A action in the same family as copy and paste, plus Ctrl+F and Escape.
- Try compact volume feedback and distinguish holding Ctrl during a copy drag.
- Give Adobe numeric controls distinct feedback for fine and accelerated adjustments. Preserve the existing pen, rotation and eyedropper gestures.

## 3.3 · Settings and diagnostics

- Simplify the settings layout and preview individual click effects without adding a full motion editor.
- Show measured frame rate, frame time and resource usage on demand.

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
