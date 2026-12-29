# hypr Cursor roadmap

## 2.5 · Motion Update

- Adapt the timing and stretch of ordinary shapes to recent pointer travel. Keep the hotspot fixed and soften the trail on a direction change.
- Carry momentum through interrupted Adobe tool switches. Let a caret separate into resize beads and let those beads fan out into the move cursor.
- Give **Busy** and **Working in background** the same curved smear as the main dot and a weighted companion that continues orbiting when the pointer stops.
- Morph between scrolling, zooming in and zooming out on Adobe timelines. Keep the pointer visible during a held layer reorder in After Effects.
- Let the leading bead grow during a horizontal value drag in After Effects. Ease back to equal bead sizes when the drag stops.

## Design review · Undo and redo

Keep the existing orbit around the plain dot. Compare the following ideas in a motion study before changing the app.

- **Use the existing shape.** Move a short accent through the caret from bottom to top on undo and reverse it on redo. For a numeric value, pass the accent from the center to the left or right bead. Keep all geometry anchored.
- **Fit the arc to the silhouette.** Let the arc follow the outer contour of the caret or the bead group with constant clearance. Check legibility over small numbers.
- **Return to the dot briefly.** Fold the current shape into the dot, play the existing gesture and reopen the correct shape. Check whether rapid repeats distract from editing.

## Planned after 2.5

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
