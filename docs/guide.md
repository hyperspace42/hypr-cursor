# hypr Cursor 3.6 user guide

[Project on GitHub](https://github.com/hyperspace42/hypr-cursor) · [Download for Windows](https://github.com/hyperspace42/hypr-cursor/releases/latest)

hypr Cursor turns the Windows pointer into a dot that changes shape as you work. Its center marks the click position, even when the animation stretches away from it.

## Get started

1. On Windows 10 or 11 x64 with .NET Framework 4.8, extract the archive ending in `Windows-x64.zip` to a permanent folder. If you’re upgrading, first right-click the old version’s tray icon and choose **Quit**.
2. Run `hypr Cursor.exe`. Click the tray icon to open settings or right-click it to pause the cursor, change startup behavior, or quit. Closing the settings window leaves the cursor running.
3. Use **Ctrl+Alt+Shift+F** or the switch in the top bar to toggle between hypr Cursor and the Windows pointer.

Choose English or Russian next to the theme button in the top bar. New installations start in Russian with the dark theme. Upgrading preserves your saved preferences.

To change the shortcut, open **System**, click the current combination, then press the new keys. Use Ctrl, Alt, or Shift with a letter or digit, or a function key from F1 to F24 except F12. While recording, **Esc** cancels and **Backspace** restores the default. The adjacent switch disables the shortcut. In the standalone HTML preview, the shortcut only works while the page has focus.

The full settings window uses [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/). If it’s missing or unresponsive, a basic panel lets you adjust the dot size and toggle the cursor, morphing, the shortcut, and startup. Install or update WebView2, then reopen settings. You can run hypr Cursor without installing Adobe software or Node.js.

## Preview and test changes

The **Windows**, **After Effects**, and **Premiere Pro** tabs control the preview. On the desktop, hypr Cursor detects the active program automatically.

- In **Windows → States**, select a card to preview a shape. Try **Hand** and hold the left mouse button over the large preview to see the grip.
- Click **Compact mode** in the top bar to keep a live preview and the six settings tabs in a narrow window. Use the same button to restore the gallery and the previous window size. The next session opens in the full window.
- Click **Transitions** to play a sequence. To loop a particular transition, open **Two states**, choose the start and end shapes, then click **Play**.
- Slow the preview to **½×** or **¼×** to inspect a transition. Switch the default dark background to white or a checkerboard to check the outline.
- After an edit, click **Compare** to see the previous settings. Press **Ctrl+Z** to undo the change.
- Open **Test** to type or select text, drag the artwork, resize it by the handles, and scroll in both directions. With the artwork focused, the arrow keys move it and **+** and **−** resize it.

## Shape, color, and motion

**Shape & halo** starts with an 8 px dot, a 15 px trail and 3 px between dots. Over a link, the dot takes on the accent color and grows to 110% of its normal size. Set **Size on links** to **100%** to keep its diameter unchanged. The halo starts at 20 px and 25% opacity.

Turn on **Cursor shadow** in **Shape & halo** to cast a soft shadow beneath the cursor. The halo stays clear. The shadow is off by default.

Turn on **Live halo** in **Shape & halo** to let the halo stretch and follow the moving dot. It settles back around the pointer when you stop. This effect is off by default.

**Color** lets you choose the cursor color, accent, and outline. The initial accent is coral red (`#FF7166`) and the outline is 1.3 px wide. **Halo color** becomes available when the halo is on.

Under **Outline**, **Auto** uses white for dark fills, black for light fills, and gray for a mix of very light and very dark colors. During a transition, the outline stays a single color as the fill changes. Choose black, white, or a custom shade to lock the color. Set **Outline width** to zero to remove it.

**Adaptive contrast** adjusts the outline to the brightness around the dot. In the preview, it uses the selected backdrop. Picking a manual outline color turns this option off.

**Motion** starts with morphing enabled, the **Elastic** profile, a 400 ms transition time, 45% bounce, 50% trail inertia and 100% scroll length. **Stretch** starts at 100% for the dot and 150% for other shapes. You can adjust them independently or try **Soft** and **Precise**. The dot stays round while dragging.

Open **Motion** to start a loop. Select a control to see an example and adjust it while the animation plays. **Stretch → Others** shows one short movement and settles. Move the slider again to replay it. In After Effects this shows a layer reorder, and in Premiere Pro it shows a slip edit. Select **Preview motion** to resume after inspecting a single cursor.

**Fluid Motion** uses your approach speed and the time since the last change of shape. At moderate speed you get the most bounce. Fast passes and repeated switches settle sooner. Use **Bounce** to set the strength. The click position stays under the pointer throughout.

Try reversing direction halfway through a resize, or switching between Slip and Slide in Premiere Pro while the rails are still displaced. The new shape picks up motion from the visible one. The same applies when a pressed caret opens into a pair of dots or a window grip releases.

[Compare all three profiles](https://github.com/hyperspace42/hypr-cursor/blob/main/docs/hypr-motion-profiles.mp4) along the same path at normal and quarter speed. Watch the stops and sharp turns. The numbers on the right show trail length in pixels, measured from the dot’s center.

## Cursor replay

1. Right-click the tray icon and choose **Cursor replay → Remember the last 10 seconds**. This starts a temporary buffer for the current session.
2. Reproduce the transition and choose **Cursor replay → View replay…**. The player opens a snapshot. Reopen it for a fresh one.
3. Use **Space** to pause and **←** or **→** to step through samples. Switch between a centered view and **Show path**. The small view shows the cursor at actual size.

Replay samples up to 60 times a second, independently of the display refresh rate. It keeps cursor shapes, timing, click waves and relative movement in memory. Screen images, sampled colors, absolute desktop positions, typed text, key codes, app names and clipboard contents are excluded. The animation can show the input language code, Caps Lock state and actions such as saving or copying.

Recording starts off and resets on exit. Uncheck **Remember the last 10 seconds** to discard the buffer. A snapshot already open in the player stays available until you close it. **Save HTML** writes a standalone local file you can open in a browser. Review the movement and action names before sharing.

## Typing and sleep

Select **Windows → Typing** and press **1–3** to choose an animation. **Pulse** passes a change in size from bead to bead. **Rhythm** carries a single wave along three vertical strokes. All three styles share the same beat. When typing ends over a link, the two outside beads return in sequence and the link takes on its configured size and color. Set the timing in **Typing & sleep**.

| Setting | What it controls | Default |
| --- | --- | --- |
| Typing threshold | Number of characters needed to start the timer, from 1 to 10 | 4 |
| Start delay | Delay after reaching the threshold, from 0 to 2,000 ms. More characters don’t restart this timer. | 0 ms |
| After the last key | Pause after the last key, from 200 to 3,000 ms in 50 ms steps | 500 ms |

If the pause ends before the entry delay, the indicator never appears. To change the speed of the transition itself, use **Motion → Transition time**.

After a pause, the two outside dots rejoin the center one at a time. Over text, all three merge and stretch into the caret. Press **Ctrl+V** while the typing indicator is visible to see the upper bead slide down the caret. You can replay each transition in **Two states**.

Moving the mouse across standard controls preserves the count and animation. If you resume typing within 650 ms of the indicator starting to disappear, it returns immediately. Clicking, changing windows, or pressing Tab or Esc resets the count. Shortcuts with Ctrl, Alt, or the Windows key don’t count, even if you release the modifier first.

hypr Cursor counts keystrokes without recording text. With the pointer still, unmodified letter shortcuts can trigger the indicator in apps that don’t expose a system caret. In After Effects and Premiere Pro, typing requires a text pointer or a system caret so single-key tool shortcuts don’t trigger it.

### Selecting text

When you press the left mouse button to select text, the caret gets shorter and a little wider. It stays straight as you drag and springs back when you release the button.

If you drag selected text over a blocked target, the caret opens into the unavailable symbol. As you return to a text field, the slash retracts and the ring narrows back into the caret. Preview either direction with **Text** and **Unavailable action** in **Two states**.

### Save and window movement

Press **Ctrl+S** while the pointer is a plain dot to pull a small accent bead into it. The animation acknowledges the shortcut. It cannot confirm whether the app saved the file. **Ctrl+Shift+S** and the global cursor toggle take precedence.

Drag a window by its title bar to see the four dots compress. On release they spring outward and gather into a single dot. Toggle **Save** in **Effects → Keys** and **Window weight** in **Effects → Mouse**.

### Sleep

Preview an accelerated cycle in **Windows → Reactions → Windows → Sleep**. In **Typing & sleep**, turn **Sleep** on or off, set **Sleep after** to 1–60 seconds, and toggle **Adaptive idle** and **Wake response** independently.

By default, the halo starts dimming after 3.2 seconds. The dot keeps its shape and size until it becomes a gently swaying arc at 10 seconds. The halo disappears by 17 seconds. By 25 seconds, only a small, breathing dot remains. The first movement wakes the cursor.

## Windows interactions

In **Reactions**, choose **Mouse**, **Keys** or **Windows**. Click a card to preview the action even when its switch is off. Side buttons, media keys and Windows shortcuts each share one switch across the actions shown on their card. Changes also appear in the settings panel.

- **Copy, cut, and paste.** In a text field, **Ctrl+C** splits the caret into two dots horizontally. **Ctrl+X** splits them diagonally. During typing, the left bead scoops under the middle one as the accent swings upward. Press **Ctrl+V** before the pair settles to carry that swing into the paste. With **Ctrl+V**, the accent bead slides down the caret and flows back into the gradient. Pasting immediately after copying keeps both dots in motion. Select all and Cut are built-in reactions, like Copy and Paste. hypr Cursor never reads clipboard contents.
- **Long press.** Hold the left button still over a dot or link for 420 ms to draw an arc. On release, the ring expands and fades over 440 ms.
- **Repeated clicks.** Nearby ripples push the earlier waves outward and reduce their brightness where they overlap. A single click keeps its usual timing. Try alternating the left and right buttons.
- **Resizing.** When you leave a text field for a resize handle, the ends of the caret separate into two dots. At a window corner the pair swings around its center. When Windows switches to the move pointer, the two dots split into four. Try these transitions in **Two states**.
- **Busy** and **Working in background** follow the Windows busy indicators. When you can interact again, the main dot curves back to the click position and the smaller dot continues its orbit. Reversing the change keeps both dots in motion. The accent dot lags behind the moving pointer, catches up in orbit and flows back into the main dot when loading ends. Adjust the main smear with the dot's stretch and trail controls. Set stretch for other shapes to zero to remove the extra lag. The large preview shows the orbit independently of mouse movement.
- **Dragging.** A plus beside the dot means Windows is offering to copy the item. When you move from a blocked area to a valid copy target, the slash swings out of the circle and becomes the plus. Try **Unavailable action → Drag to copy** in **Two states**. The plus survives brief gaps between copy signals. Recognized move arrows from NanaZip, 7-Zip and WinRAR use the plain dot. When Windows offers to create a shortcut, the two arms of the plus fold into an arrow. Holding Alt alone does not trigger it. Switch off **Create shortcut** to keep the native shortcut pointer. If File Explorer or OneCommander hides the pointer during a drag, a plain dot remains visible.

Open **Effects → Mouse** and select **LMB**, **RMB**, **MMB**, **Hold**, or **Release** to loop a gesture in the large preview. Select it again to restart. Try **¼×** to inspect the timing. Previewing a gesture leaves your settings unchanged.

- **Side buttons** roll a small dot to the left for Back and to the right for Forward. On a caret, the dot rolls out of the stem. During typing, Back carries the right bead left under the center while the left bead travels over it. Forward mirrors this path. Press the other button to reverse the roll. The cursor settles on the new target. Only characters typed after navigation count toward the next typing animation. Mouse software that remaps these buttons to keyboard shortcuts may bypass the effect.
- **Rapid clicks** soften the press and rebound. Pause briefly or hold the button to restore the full response.
- **Motion → Follow delay** controls how quickly secondary elements catch up to the pointer, including the second dot, copy badge, layer reorder bars, volume arcs, language and Caps Lock indicators. The range is 0–150 ms and the default is 65 ms. The language and Caps Lock bubbles take 20% longer to follow than other elements. Setting either **Follow delay** or **Stretch → Others** to zero keeps them aligned with the pointer. The click position always follows the mouse immediately.

- **Ctrl + wheel** shows the compact zoom indicator in File Explorer and other apps. In Telegram Desktop, FAgram and AyuGram it shows fast vertical scrolling, even if the general zoom effect is off. Browsers and Adobe editors keep their own zoom rules.
- **Scrolling** carries the accent across the drop after a reversal. The outline responds immediately. **Follow delay** sets the color lag.
- **Dragging** spreads the companion dots slightly under tension. A quick release produces more rebound than a careful stop.

The same group controls click ripples, bounce after dragging, Ctrl-drag and reactions to native Windows sliders. Enable **Follow cursor** to move both left- and right-click ripples with the pointer. By default they stay where you clicked. The Adobe pen marker stays on the anchor point.

Hover over a row or focus it with **Tab** to preview it. **Unavailable action** always appears when Windows signals that an action is blocked. Click the row to replay it. **Undo and redo** move the accent along a caret or through the beads of a numeric control. The dot keeps its orbit.

Open **Effects → Keys** for keyboard shortcuts, including undo and redo (**Ctrl+Z**, **Ctrl+Y**, **Ctrl+Shift+Z**), and volume feedback. These switches control the animation only. Your application still handles the shortcut, drag or volume change.

- **Select all (Ctrl+A)** splits the caret into two connected handles. While typing, the two outer dots become the handles and the middle dot stretches between them. Press **Ctrl+C** to roll the handles into two separate dots.
- **Confirm (Enter)** gives the dot, link and text caret a short press and rebound. During typing, the outer beads jump inward and return without interrupting the wave. Press Enter once or hold it for a single response. Modified shortcuts, Backspace and Delete stay quiet. Preview all four shapes in **Windows → Reactions → Keys → Confirm**.
- **Linked shortcuts** carry the moving dot into the next gesture. Press **Ctrl+A → Ctrl+V** to turn the ends of the selection into two dots that roll into place together. Click **Select all** or **Cut** in **Reactions → Keys** to preview **Ctrl+A → Ctrl+C → Ctrl+V** or **Ctrl+X → Ctrl+V** without changing your clipboard.
- **Keyboard language** shows the two-letter language code reported for the focused window, such as **DE** for German, **UK** for Ukrainian or **JA** for Japanese. The letters arrive one at a time above the pointer. Switching between US and British English keeps **EN**, so no bubble appears. The indicator also stays hidden if Windows cannot resolve a two-letter code.
- **Caps Lock** shows an uppercase A in the accent color when enabled and a lowercase a in the main color when disabled. Both indicators leave the typing animation running.
- **Find (Ctrl+F)** opens a small magnifier around the click point. While typing, the dots join the rim of the lens. Its handle retracts first, then the lens closes back into the dot or caret. Both keyboard effects work on the dot, links and text fields. Holding a key plays the effect once.
- **Ctrl + drag** adds a second bead once the dot or link has moved at least 4 logical pixels with the left button held. Press or release Ctrl during the drag to see the bead separate or return. A copy badge or blocked target reported by Windows takes priority.
- **Windows shortcuts** opens a crosshair on **Win+Shift+S** or **Print Screen**. It stays centered while the Windows snipping overlay shows its selection crosshair. **Win+V** opens three dots that return one at a time.
- **Media keys** responds to Play/Pause, Next and Previous. Two pause bars fold into a play triangle. Rapid presses reverse the motion in place. This confirms the key press without reading playback state or track information.
- **Volume** shows changes on the default Windows media output. Hold a volume key to keep the arcs open through the auto-repeat delay. Steps up to 730 ms apart keep both arcs extended. The arcs open with the level and close to a dash on mute. If the device is unavailable, the volume keys provide approximate feedback. No audio is recorded.

Click **Grab** to replay the press and release. When Windows reports a title bar drag, four dots follow the window, including in Premiere Pro and After Effects. Moving a clip inside the editor keeps the ordinary dot. In Chromium apps such as ChatGPT and Codex, column and row dividers use the matching horizontal or vertical resize cursor.

### Scrolling and middle-click

Quick wheel steps lengthen the drop automatically. Click either scrolling card in **States** to see a single scroll accelerate and settle back. Reverse direction and the accent flows to the opposite end. The drop stays for 400 ms after the last wheel step if the mouse is still. As it folds back into the dot, it widens across the scroll axis and springs back. Adjust **Bounce** to control the rebound.

Move 6 logical pixels across the scroll axis or 12 along it to start returning to the shape under the pointer. When you move sideways, the colored tip bends into the direction of travel as the trail takes over. Try **Vertical scroll → In motion** in **Two states**.

Typing, deleting, or submitting text interrupts the scroll animation. With the mouse still, the app ignores residual wheel input for another 180 ms.

A middle-click opens the dot into a small accent ring and closes it around the same point. Autoscroll shows four stationary arcs at the origin and a directional drop as you move away. To try it in **Test**, middle-click either scrolling area, move away, then return to the starting point. Press **Esc** or middle-click again to exit. If you hold the middle button and immediately drag, releasing it ends autoscroll. Other apps control their own autoscroll behavior.

## Browsers

In **Effects → Apps**, scroll to **Browsers** to preview or toggle each reaction. These reactions work when a supported browser is active. No extension is required.

| Action | What you’ll see |
| --- | --- |
| Open or restore a tab with Ctrl+T or Ctrl+Shift+T | A drop separates from the dot and unfolds into a plus. |
| Close a tab with Ctrl+W | Two dots meet in the center. If you close a tab while the opening animation is playing, the plus folds into a bead and arcs back to the center. |
| Switch tabs with Ctrl+Tab or Ctrl+Shift+Tab | The bead follows the direction of the switch. Reverse direction mid-flight and it slows down, then retraces its arc. |
| Hold Ctrl and use the wheel, +, −, or 0 | The cursor shows zooming in, zooming out, or resetting the zoom. |
| Follow a link, press F5 or Ctrl+R, or trigger a browser loading signal | The arc shortens along its orbit, then the remaining bead moves into the dot. A second load during the return reopens the arc in place. The animation runs briefly if the browser provides no timing information. |
| Leave the pointer still in full screen | When the browser hides the pointer, the dot and halo shrink into the center. This can happen outside video playback, too. |

For link detection, hypr Cursor queries Windows for the role of the element under the pointer. It doesn’t read URLs or page contents. Autoscroll takes priority over browser reactions.

## After Effects and Premiere Pro

Turn on hypr Cursor and **Motion → Morphing**. Select the editor in the top bar and enable **Replace cursors in After Effects** or **Replace cursors in Premiere Pro**.

Press **1–7** to preview common tools. **All cursors** opens the catalog of 52 After Effects shapes or 78 Premiere Pro shapes. Browse by group or search by tool name or file. Hover over a card to preview the tool and its click animation. For **Zoom**, use the wheel over the preview or choose **+** or **−**.

The click position stays fixed when you switch tools. Moving from Pen to Eyedropper carries the stroke into the pipette. Moving from Razor to an unavailable Razor adds only the prohibition mark. If you switch again mid-transition, the next animation starts from the current shape.

- Selection, direct selection, and ordinary movement use a plain dot. Rotation handles share a design across corners. Trim start, trim end, copy, and unavailable actions have distinct indicators.
- Creating and editing text use the same icon for each orientation. You can still bind the tools separately.
- **Adjust value** responds to the speed of a numeric drag. The leading bead compresses against the center as you make small adjustments. The beads spread out during a fast sweep. After Effects also responds to **Ctrl** for fine adjustment and **Shift** for a larger step. When you hit a limit, keep the mouse button down and reverse direction. The beads follow the new direction even if the editor briefly holds the pointer in place. Premiere Pro follows movement speed. Preview both under **All cursors → Adjust value**. This changes the animation only.
- **Zoom tool +** and **Zoom tool −** show a persistent magnifier while the editor reports that tool. Its center stays on the click target. To preview the transition, select the magnifier and scroll over the preview. It folds into the compact zoom indicator and reopens 320 ms after the last wheel step. In **Two states**, pair the magnifier or wheel zoom with horizontal or vertical scrolling to see the gradient flow between them.
- **Rotation** turns slightly on a short drag. Crossing the point where you pressed no longer flips the cursor. Wider circular gestures turn the arc farther. The pen tangent follows a pulled handle and grows with the length of the drag. On recognized timeline handles, Slip and Slide, the leading side responds to direction and speed. These gestures show mouse movement. They do not measure an angle or read the playhead time. **Motion → Stretch → Others** at zero turns off this extra motion.
- Shared tools use the same shapes and timing in both applications. When you switch from **Hand** to **Wheel zoom +**, the side arcs fold into the dot. In After Effects, release the middle button after panning the timeline to return to the tool under the pointer, even if the mouse stays still. When you move from a numeric adjustment to a text tool, the two outside beads form the ends of the caret.
- Ordinary input fields use the same gradient caret as Windows. The type tools share a shape with their matching text-frame tools. Horizontal and vertical versions are rotated by 90 degrees. Typing uses the same delays as in Windows.
- Scrolling after typing, reversing the wheel, or moving immediately after zooming starts the next transition from the visible shape.

### Premiere Pro

The wheel shows horizontal scrolling on a recognized timeline and vertical scrolling in Export and other panels. **Ctrl+wheel** shows vertical scrolling. **Alt+wheel** shows zoom. Premiere Pro controls what the wheel actually does.

If Premiere Pro hides the panel name, hypr Cursor looks for the narrow toolbar docked to the left of the timeline. In a different layout, hover over a clip edge or move the Razor tool over the timeline. The app can remember a timeline that has its own panel window. If detection fails, the animation defaults to vertical scrolling.

Dragging an existing clip keeps the dot under the pointer. When you add material from the Project panel, including audio or captions, a plus appears at the lower right. A blocked target shows the unavailable symbol.

**Audio fade** and both transition edges in Premiere Pro use the same tilted square with rounded corners. Hold the mouse button to pull it into a slightly smaller circle. The corners spring back on release. The center of a transition and normal clip trim keep their own shapes.

At a cut, the accent bar marks the edit point. The dark arm shows which side will change. When **Ctrl** activates a rolling edit, the arm extends to both sides. Release **Ctrl** to return to a single edge.

The mark below the dot shows what happens to the gap. **Lift** leaves a break between two short strokes. **Extract** closes them into a minus. **Insert** opens a plus. The dot stays at the edit point.

### After Effects

- **Reorder layers** peels one line away from the dot and unfolds the second from underneath it. When you reach a blocked target, the two lines join to form the slash. Moving back separates them again.
- **Layer edge** places a short vertical bar between two beads. The cursor holds this shape when the mouse rests on the edge. Numeric drags retain a round center. The leading bead grows even on slow drags and settles when you stop.
- Layer markers can share the same horizontal handle as layer edges. On a recognized timeline these handles use the same bar and beads. Window borders and panel splitters keep their usual resize behavior.
- Hold the middle button over a recognized timeline to pan with the closed hand. The browser autoscroll indicator stays out of the way.

Use **Alt+wheel** on the timeline to see the zoom animation. In an unnamed timeline, hypr Cursor looks for the search box beside the timecode. If that box is hidden, hover over a layer bar with Pan Behind (Y) so the app can recognize the panel. Other panels keep their usual scroll animation.

### Pen and Eyedropper in both editors

In **Effects → Apps**, enable the reactions for the tools you use. Both depend on recognizing the active tool.

- **Pen** stays visible while you drag a tangent in the same panel. When you add an anchor point, a round marker appears at the click position and fades away.
- **Eyedropper** samples the on-screen RGB value of a single pixel and keeps it only in memory. Hold the left mouse button to keep the pipette filled. The fill recedes when you release it. When you use an automatic outline, its color changes smoothly as you sample lighter and darker areas. HDR, linear color, and averaged sampling can produce different values in the editor. Windows excludes the cursor layer from screen capture during sampling, so the eyedropper may be missing from recordings. If exclusion is unavailable, including on Windows 10 before version 2004, the tool retains its normal color.

The cursor starts returning to its previous shape 320 ms after the last wheel step. To help detect wheel zoom in an unnamed Composition panel, move the Zoom tool over it. hypr Cursor remembers a separate panel until you switch windows. If several panels share a window, the wheel may still show scrolling.

Both editors can briefly return the standard Windows arrow while the pointer is still. hypr Cursor keeps the last confirmed tool at the same spot in the same active panel. Moving, changing tools, switching panels or using the keyboard ends this protection. Drop targets, busy indicators and completed color picks can disappear at rest. In After Effects, **Ctrl+Z** shortens tool transitions by 20% for 400 ms.

### If the wrong tool appears

hypr Cursor recognizes known After Effects 2026 and 2027 cursors using built-in fingerprints. The index contains no Adobe images. On the first unfamiliar pointer, a background task looks for the cursor files beside the running AfterFX.exe on a local drive. If that location is unavailable, it checks the standard Adobe folder in Program Files. Premiere Pro uses its local cursor images in Program Files. It accounts for differences in scale, color, and transparency. For similar tools, it also compares the full image and margins to distinguish zoom directions or regular and ripple trims. Unrecognized visible pointers fall back to a dot. During a recognized layer reorder, the indicator stays visible even if After Effects hides its own pointer.

In After Effects, hold the left mouse button over a number and drag. The ends of the bar pull apart into two beads while the center stays on the value. Click to edit and the sides draw into the text caret. Changing direction mid-gesture continues from the current shape.

In a CEP extension hosted by either editor, a horizontal system resize cursor inside the panel indicates a draggable number. While dragging, the beads follow the gesture even if the extension temporarily switches to the arrow. Native window borders and Chromium column dividers keep their resize cursors. A custom divider that uses the same CSS `ew-resize` signal as a number inside a CEP panel may also look like a numeric control.

Holding **Ctrl+Alt** over 3D text suppresses temporary camera and orbit icons. Selecting either tool directly still shows its cursor. **Space** starts or stops playback without flashing the hand. Hold **Space** and drag to pan with the hand.

To override a match, select the desired shape in the catalog, choose the zoom direction if applicable, and click **Bind**. Move over the corresponding tool in the editor and press **F8** within 30 seconds. The app saves only an image fingerprint for that application. Click **Unbind** to restore automatic detection. You may need to repeat the binding after changing display scaling.

## System settings

Open **System → Settings** to adjust how the cursor behaves across apps. Expand **Screen capture**, **Exclusions** or **Updates** for their controls.

- **Exclusions** keep each listed app’s own cursor. Click **Choose EXE** or type an executable name and click **Add**.
- **Pause in games** is on by default for recognized full-screen games and games that restrict mouse movement.
- **Battery saver** caps updates on battery power at 90 per second during motion and 30 while idle.

### Diagnostics

Open **System → Diagnostics** and move the pointer outside the settings window. The chart shows the last 30 seconds. **Pause** freezes the readings and stops sampling. **Resume** starts a fresh chart. Leaving the tab or minimizing the window stops sampling too.

If **Overlay covered** appears, check the app name below the chart while hovering over the affected area. If that app has an overlay, temporarily disable it to check whether the animated cursor returns. Diagnostics resolves the executable name locally and does not record window titles or screen content.

**System → Settings → Static dot when covered** is off by default. When enabled, it temporarily replaces the standard Windows arrow for the current session while a window covers the animated pointer. The saved scheme stays intact. The original arrow returns when the obstruction clears, you pause the cursor or you enter an excluded app. The option leaves private tool cursors, text, links and hidden pointers alone. The Windows arrow stays visible if a safe backup is unavailable. Shell menus have their own fallback.

- **Cursor frame rate** counts frames submitted by the app, including ripples. Multiple layers drawn together count once. Sampling the pointer or moving a previously drawn frame adds no frames. A stationary cursor can reach zero FPS.
- **Average interval** and **P99 interval** use the latest active sample in the chart. At least 99% of its intervals were at or below P99. Idle time, hidden cursors, battery rate limits and gaps across monitor refresh changes are excluded. A dash means there are no eligible intervals.
- **Peak over 30 s** retains the longest interval in the chart. **Slow frames over 30 s** counts intervals longer than 1.5 refresh periods on the current display at the time of each frame. At 240 Hz that threshold is 6.25 ms. These measurements describe the app's output cadence. They do not measure display latency.
- **CPU usage** and **Memory** cover the main hypr Cursor process, excluding the separate WebView2 and recovery processes. CPU is a share of total processing capacity. Memory is the working set in MiB.

### Updates

**System → Settings → Updates** checks the latest stable GitHub release shortly after launch and once per day while the app runs. Turn off **Check automatically** to use manual checks only. The setting stays on this computer. The check contacts GitHub with the app version and sends no cursor history, project data or preferences.

Select **Update and restart** to download the Windows x64 ZIP. The app verifies the release URL, archive size, SHA-256 digest and executable identity before quitting. It then replaces the EXE at the same path and starts the new version. If the replacement fails to launch, the updater attempts to restore the previous executable. The portable EXE is unsigned. A checksum verifies the download against GitHub's metadata and does not establish a separate publisher identity.

In protected folders, Windows may ask you to confirm the copy. If Windows blocks it, open **GitHub** in the update section and extract the ZIP to a writable folder. Quit the old copy before starting the new one. If you change folders, re-enable startup from the new location.

### Screen capture

New installations enable **Hide in screenshots** and leave **Hide in screen recordings** off. Both controls cover the pointer and click ripples, including those over Settings. Upgrades preserve existing choices.

Windows applies [one capture setting per window](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity). When the switches differ, hypr Cursor uses the recording setting by default and switches to the screenshot setting for 750 ms after **Win + Shift + S** or **Print Screen**. The override continues while the custom crosshair is visible during area selection. Recordings use the same setting during this interval. Instant captures can beat the switch. Other screenshot shortcuts use the recording setting. Turn both switches on for continuous exclusion.

Exclusion requires Windows 10 version 2004 or later and a compatible capture app. Your pointer stays visible on your display. If a recorder adds the system pointer separately, turn that option off in the recorder.

### Displays and Windows menus

hypr Cursor follows the monitor under the pointer. On a 240 Hz display, it checks the mouse position up to 480 times per second while moving. It reuses the current image between frames and redraws the cursor and click waves at the display rate. On displays above 250 Hz, it checks the position once per frame. Below 60 Hz, it uses enough checks per frame to reach at least 120 per second. After a stall it skips missed frames and checks for a newer position before continuing.

Once motion and transitions stop, checks drop to 60 per second on a 240 Hz display or 85 on a 170 Hz display. Moving, clicking, or scrolling wakes the app immediately. The sleep animation continues at rest. Actual timing depends on Windows timers and system load.

Display information refreshes automatically after connecting a monitor, changing scaling, or waking the PC. For mirrored displays, the app uses the higher available refresh rate. The input and drawing thread runs at above-normal priority and samples the pointer promptly after a missed frame. Battery limits still apply. Most app-specific pointers keep their original appearance, with exceptions for browser autoscroll and enabled Adobe profiles.

The taskbar uses the animated cursor whenever Windows lets the overlay stay on top. Opening Start, Search or a taskbar menu can raise the same taskbar above desktop windows. In that case, Windows shows a static dot with your color, outline, and halo. The animation resumes when the overlay can appear above the taskbar again.

For the static dot, hypr Cursor temporarily replaces the active standard pointer (arrow, link, or text) in the current Windows session. Leaving the panel or pausing restores it. A separate recovery process restores the pointer after a crash. Your saved Windows cursor scheme stays intact. Private pointers and cursors that cannot be backed up keep their original appearance. The overlay may be unavailable on the secure desktop or in exclusive full-screen mode.

## Presets, startup, and removal

Open **Presets** to save a style or import and export JSON files. A preset includes shape, colors, motion, and effects. Language, startup, shortcuts, tool bindings, and exclusions stay on your computer.

### App profiles

1. Open **Presets → App profiles**. Click **Choose EXE** or type an executable name, such as `AfterFX.exe`.
2. Select **Global settings** or a saved preset and click **Assign**.
3. Use **Disable an effect…** below the app to turn off individual effects. For example, you can hide the volume indicator only in Premiere Pro. Click the **×** next to an effect to use the current preset or global setting again.

The app under the pointer determines the style. Unassigned windows use your global settings. Apps with the same executable name share a profile, regardless of folder or version. Exclusions and game pause take priority.

Changing or deleting a preset keeps the effects you disabled for each app. Apps that used a deleted preset return to global settings. **Unbind** clears both the preset assignment and the disabled effects for that app. Both stay local and are omitted from exported presets. The full preset library requires WebView2.

### Settings and startup

Upgrades keep your existing settings. **Reset** restores only the active settings tab. Within **Effects**, it applies to the selected group. Only resetting **System** resets the shortcut. Presets, app exclusions and Windows startup settings stay intact.

| File | Location |
| --- | --- |
| Settings | `%LOCALAPPDATA%\hypr Cursor\settings.json` |
| Presets | `%LOCALAPPDATA%\hypr Cursor\presets.json` |
| Effects disabled per app | `%LOCALAPPDATA%\hypr Cursor\app-effects.json` |

**System → Settings → Start with Windows** registers the executable in your Windows Run key with the `--startup` argument. A second process with `--guard` restores pointer visibility after a crash.

Before moving or deleting the app, turn off startup and choose **Quit** from the tray menu. If you move the app, launch it from its new folder before enabling startup again.
