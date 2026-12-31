# hypr Cursor

A small animated pointer for Windows 10 and 11. The dot stretches as you scroll, splits into three beads as you type and samples the color under the After Effects eyedropper. The click stays at the center.

[**Download for Windows x64**](https://github.com/hyperspace42/hypr-cursor/releases/latest) · [Release history](https://github.com/hyperspace42/hypr-cursor/releases) · [User guide](docs/guide.md) · [Build and test](#build-and-test)

## Windows and browsers

[![A moving halo, middle-click ring, scrolling, text selection, Enter, Windows shortcuts, media keys and loading](docs/cursor-in-motion.gif)](docs/cursor-in-motion.mp4)

[**Watch all 27 scenes**](docs/cursor-in-motion.mp4) · 1 min 28 s · 60 fps

## What's new in 3.6

**3.6.2** fixes cursor flicker under overlapping windows. It also keeps the pointer visible during file drags and clears stale tool icons when you switch apps. [Troubleshoot a covered cursor](docs/guide.md#diagnostics).

- **Press Enter.** The dot, link and caret compress and spring back. While typing, the two outer beads hop toward the center and return. Preview all four under **Windows → Reactions → Keys → Confirm**.
- **Try the new mouse gestures.** Middle-click opens the dot into a ring. Turn on **Live halo** in **Shape & halo** to let the halo stretch and follow your movement. In Telegram Desktop, FAgram and AyuGram, **Ctrl + wheel** shows fast scrolling.
- **See Windows shortcuts and media controls.** **Win+Shift+S** shows a crosshair during area selection. **Win+V** opens a row of dots. Hold a volume key and the arcs stay open while Windows waits to repeat it.
- **Choose effects per app.** Keep a preset and turn off individual reactions in **Presets → App profiles**. Switch to **Compact mode** when you want the preview and controls side by side in a smaller window.
- **Check for stutter.** The cursor can move between redraws, and overlapping click waves keep their stacking order. **System → Diagnostics** shows frame intervals, the longest pause and a count of slow frames over 30 seconds.

## After Effects and Premiere Pro

[![Adjusting values, sampling a color and moving a layer in After Effects, then using the razor, rolling trim, audio fades and timeline zoom in Premiere Pro](docs/adobe-in-motion.gif)](docs/adobe-in-motion.mp4)

[**Watch all 13 Adobe scenes**](docs/adobe-in-motion.mp4) · 47 s · 60 fps

**After Effects** starts at 0:00. At 0:12, watch the leading bead respond to fine adjustment with Ctrl and a faster drag with Shift. Reverse direction after reaching a limit and the other bead takes over.

**Premiere Pro** starts at 0:24. Follow the edit point from one side of a cut to the other, drag an audio fade and switch from timeline zoom to the Zoom tool.

## What you can do

- **Select text.** The caret compresses when you press the left mouse button and stays straight as you drag. Move selected text over a blocked target and the caret opens into a ring. Drag back and the ring narrows into the caret again.
- **Save and move.** Press **Ctrl+S** over the dot to pull in a bead of color. Drag a window by its title bar and four dots take the weight, then spring back together on release.
- **Switch tools.** The Zoom tool has a persistent magnifier. Wheel zoom keeps the smaller dot. In After Effects and Premiere Pro, the cursor follows the direction of a rotation, a pen drag or a timeline edit.
- **Use a different style in each app.** Assign a preset to an executable in **Presets → App profiles**. The style follows the window under the pointer. Other apps keep your global style.
- **[Check performance](docs/guide.md#diagnostics).** Open **System → Diagnostics** for a 30-second graph of refresh rate, frame intervals, CPU usage and memory.
- **[Replay the last 10 seconds](docs/guide.md#cursor-replay).** Enable **Cursor replay** from the tray, then slow down a transition or step through it frame by frame. Recording is off by default and stays in memory until you save or discard it.
- **Choose when to update.** Under **System → Settings → Updates**, check for a stable GitHub release or let the app check daily. **Update and restart** verifies the download and replaces the portable app in place. You can turn automatic checks off.

## Get started

1. Extract the [Windows x64 ZIP](https://github.com/hyperspace42/hypr-cursor/releases/latest) to a permanent folder. If an earlier version is running, choose **Quit** from its tray menu before replacing the file. Your saved settings carry over.
2. Run `hypr Cursor.exe` and click its tray icon. New installs open in Russian. Choose **English** in the top bar next to the theme button.
3. Press **Ctrl+Alt+Shift+F** to switch between hypr Cursor and your regular pointer. Change or disable the shortcut in **System**. Closing the settings window leaves the cursor running.

The portable executable is unsigned. It requires .NET Framework 4.8. Install [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) for the full settings window. Basic controls remain available without it.

## Make it yours

![The Enter reaction during typing, the keyboard reactions gallery and per-group effects in hypr Cursor 3.6](docs/interface.png)

Start with an 8 px dot and a coral accent. Adjust the outline in **Color** and compare it on dark, white and checkerboard backgrounds. Open **Motion** to tune timing, bounce and inertia while the preview plays. **Reset** affects only the current tab.

Try **Two states → Text → Unavailable action** and press **Play**. Slow the preview to ¼× to see how the diagonal stroke recedes as the caret returns. Both videos above use the Windows renderer.

<details>
<summary>Set up an app profile</summary>

Save a style in **Presets → My presets**. Open **App profiles**, choose an EXE, select the saved preset and click **Assign**. Under **Disable an effect…**, choose any reactions you want to hide in that app. Exclusions take priority. Assignments and disabled effects stay on your computer when you export a preset.

</details>

## Compatibility and privacy

Browser reactions use Windows signals without an extension. Adobe tool recognition varies by version and panel. If a tool looks wrong, [map its pointer](docs/guide.md#if-the-wrong-tool-appears). Windows may show a static dot over Start and taskbar menus.

If you see the Windows arrow instead of the animated cursor, open **System → Diagnostics** and move the pointer over the affected area. The panel can identify an app covering the cursor. Turn on **System → Static dot when covered** to use your dot in place of the arrow while that window stays on top. See [how the fallback works](docs/guide.md#diagnostics).

The typing indicator counts keystrokes. Letter shortcuts can trigger it in some apps. hypr Cursor does not store typed text or read clipboard contents.

In **System**, exclude apps, pause in full-screen games or enable battery saving. **Screen capture** has separate settings for screenshots and video. When they differ, **Win+Shift+S** and **Print Screen** temporarily apply the screenshot setting to any recording in progress. See [capture limitations](docs/guide.md#screen-capture).

[User guide](docs/guide.md) · [Roadmap](docs/roadmap.md) · [Development notes](AGENTS.md)

## Build and test

The Windows app uses C# and Win32. The settings window uses HTML, CSS and JavaScript. On Windows x64 with .NET Framework 4.8 and Node.js, run these commands from the repository root in PowerShell.

```powershell
.\build.ps1
$test = Start-Process '.\build\hypr Cursor.exe' -ArgumentList '--self-test','build\qa' -WorkingDirectory (Get-Location).Path -Wait -PassThru -WindowStyle Hidden
Get-Content .\build\qa\result.txt
$test.ExitCode
```

The first build downloads Microsoft.Web.WebView2 from NuGet and verifies its SHA-256 checksum. The executable embeds the WebView2 license and notices, and extracts copies alongside the loader.

The self-test needs an interactive Windows session. It uses hidden windows, a separate profile and a temporary registry key. It leaves the desktop pointer and your startup entry unchanged.
