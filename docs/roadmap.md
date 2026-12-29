# hypr Cursor roadmap

## 2.5 · Motion Update

- Adapt the timing and stretch of ordinary shapes to recent pointer travel. Keep the hotspot fixed and soften the trail on a direction change.
- Carry momentum through interrupted Adobe tool switches. Let a caret separate into resize beads and let those beads fan out into the move cursor.
- Give **Busy** and **Working in background** the same curved smear as the main dot and a weighted companion that continues orbiting when the pointer stops.
- Morph between scrolling, zooming in and zooming out on Adobe timelines. Keep the pointer visible during a held layer reorder in After Effects.
- Let the leading bead grow during a horizontal value drag in After Effects. Ease back to equal bead sizes when the drag stops.
- Keep undo and redo inside the current caret or numeric control. Preserve the existing orbit on the plain dot.
- Use the approved transitions for numeric adjustment, text tools, razor availability, trim, slip and slide. Keep both sides of a rolling edit connected to one pivot.
- Share artwork and timing across matching After Effects and Premiere Pro tools. Preview future experiments outside the desktop app.
- Stagger detached marks within the existing transition time. Show the difference between Lift, Extract and Insert below the hotspot.

### Publication checklist

After visual approval, refresh the English README, interface screenshot, animation reel and transition examples from the approved build. Keep the eyedropper in the reel and omit the pen. Check the downloads and version numbers before publishing the Windows update.

## Next update

- **Interactive tools** — follow the After Effects eyedropper example. Show feedback while the user acts, then settle on release. Prototype a rotation arc that follows the drag, a pen tangent that follows the handle and a timeline scrub indicator that responds to direction and speed. Use observable tool signals and avoid suggesting exact values the app cannot read.
- **Backspace, Delete and Enter** — prototype only for the plain dot, typing indicator and text caret. Backspace pulls inward from the left, Delete from the right and Enter drops into the next line. Preserve the current silhouette and hotspot. Check held keys, rapid corrections, repeated line breaks, modifier shortcuts and interruptions by other tools. Leave these reactions out of the 2.5 build.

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
