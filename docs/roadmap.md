# hypr Cursor roadmap

## Next update

- **Interactive tools** — follow the After Effects eyedropper example. Show feedback while the user acts, then settle on release. Prototype a rotation arc that follows the drag, a pen tangent that follows the handle and a timeline scrub indicator that responds to direction and speed. Use observable tool signals and avoid suggesting exact values the app cannot read.
- **Backspace, Delete and Enter** — prototype only for the plain dot, typing indicator and text caret. Backspace pulls inward from the left, Delete from the right and Enter drops into the next line. Preserve the current silhouette and hotspot. Check held keys, rapid corrections, repeated line breaks, modifier shortcuts and interruptions by other tools.

## Later ideas

These are design directions. Release dates and default settings are open.

### Interactions

- **Save** — absorb a small accent into the dot on Ctrl+S.
- **Switch apps** — briefly split the dot horizontally on Alt+Tab.
- **Move a window** — suggest weight on pickup and release, with the pointer anchored throughout the drag.
- **Finish loading** — let the remaining arc flow into the center when a load completes.
- **Repeated clicks** — let successive waves interact without stacking bright rings.

### Personalization

- Assign profiles to individual applications, with starting presets for work, games and browsers.
- Share presets as `.hyprcursor` files. Validate and preview a preset before applying it.
- Edit gradients and the distribution of accent color.
- Offer an advanced curve editor with an immediate motion preview.

### App and diagnostics

- Check GitHub Releases for available updates.
- Replay the last few seconds of cursor animation locally using only the cursor's own state. Exclude screen capture, keystrokes, clipboard contents and typed text.
- Compare two presets side by side along the same pointer path.
- Show measured frame rate, frame time and resource usage.
