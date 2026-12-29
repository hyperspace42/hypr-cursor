# Developing hypr Cursor

Read [the guide](docs/guide.md) for user-visible behavior and [the roadmap](docs/roadmap.md) for deferred work. Keep changes scoped to the requested feature. Write documentation and commit messages in English.

## Where to change things

- Windows reports pointer and input signals in `src/Windows`. `src/Cursor/Interactions.cs` decides which state wins. Diagnose state changes there before tuning a spring to hide a detection error.
- `src/Cursor/Motion.cs` advances the pose. `Renderer.cs` draws it. `Handoff.cs` and `HandoffShapes.cs` handle transitions with their own paths. Keep input deadlines in milliseconds, integration steps in seconds and geometry in logical pixels.
- Mirror motion and drawing changes in `ui/physics.js`, `ui/cursor.js` and `ui/handoffs.js` as applicable. Keep the large preview independent of live mouse deformation. It must still play the selected transition.
- Adobe recognition and drawing live in `src/Adobe`. Keep tool IDs aligned with `ui/tools.txt` and the preview in `ui/adobe.js`. Edit the shared shapes and paths in `ui/marks.cjs` and `ui/choreography.cjs`. Build generates `ui/index.html` and `ui/marks.json`.
- For a preference, check validation, defaults, reset, upgrade, preset import/export and the native fallback under `src/App`. Keep English and Russian UI strings in sync, including `ui/en.json`. Preserve existing settings on upgrade.

## Motion and input

- Keep the dot's hotspot on the pointer. Apply inertia to the silhouette and companion beads. Keep clicks centered, preserve bead size when held and avoid rotation from pressure.
- In After Effects, grow the leading bead on a numeric drag, a layer edge or a horizontal marker drag on the timeline. Panel dividers stay symmetric. Test single-pixel steps, reversals and stationary holds.
- Keep unapproved Before/After studies in a separate preview. Compare both endpoints with the regular renderer. Shared Adobe tools use the same geometry and timing, while detection follows each application.
- Inspect the outline, contrast and spacing at actual size before judging an enlarged frame. Check dark and light backgrounds. Keep the outline a single color.
- Test short passes, mid-transition reversals, release while moving, and the final resting pose. Related shapes should share a continuous path. Preserve momentum without delaying the input. Honor reduced motion and zero stretch.
- Keep typing thresholds, idle timing and the priority of held gestures independent of animation speed. In particular, wheel ticks during middle-button panning must keep the pan active.
- Preserve native app cursors when no mapping is known. Keep browser shortcuts scoped to browsers, and test Adobe tool switches separately from ordinary text fields. Do not log typed text, clipboard contents or screen pixels.

## Verification and delivery

1. Follow [Build and test](README.md#build-and-test) from the project root on Windows x64. Keep C# compatible with the .NET Framework compiler used by `build.ps1`. Add a focused regression case in `tests` and include it in `--self-test`.
2. Check the exit code and `result.txt` for failures and skips. Use the isolated profile. For motion changes, replay the same timed input at 60, 144 and 240 Hz and inspect the rendered frames. Distinguish replay results from physical display and live application checks.
3. Keep the assembly and manifest versions in sync. Review the staged diff and run `git diff --cached --check`. Exclude builds, dependencies, private settings, local paths, raw recordings and diagnostic files from commits.
4. Push approved updates to the project repository. Create a GitHub Release only when requested. Preserve saved preferences, startup configuration and cursor recovery when replacing a running build.
