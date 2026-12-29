# hypr Cursor roadmap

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
- **Finish loading** — let the remaining arc flow into the center when a load completes.
- **Repeated clicks** — let successive waves interact without stacking bright rings.

### Personalization

- Share presets as `.hyprcursor` files. Validate and preview a preset before applying it.
- Edit gradients and the distribution of accent color.
- Offer an advanced curve editor with an immediate motion preview.

### App and diagnostics

- Replay the last few seconds of cursor animation locally using only the cursor's own state. Exclude screen capture, keystrokes, clipboard contents and typed text.
- Compare two presets side by side along the same pointer path.
- Show measured frame rate, frame time and resource usage.
