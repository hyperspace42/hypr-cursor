# hypr Cursor

An animated cursor for Windows 10 and 11. One dot stretches into a drop as you scroll, splits into three beads as you type and picks up the color under the After Effects eyedropper. The click stays exactly where you point.

[**Download 3.5 for Windows x64**](https://github.com/hyperspace42/hypr-cursor/releases/download/v3.5.0/hypr-Cursor-3.5.0-Windows-x64.zip) · [Release notes](https://github.com/hyperspace42/hypr-cursor/releases/tag/v3.5.0) · [User guide](docs/guide.md) · [Build and test](#build-and-test)

## Windows and browsers

[![From scrolling and text selection to typing, cut and paste, loading, side buttons and input indicators](docs/cursor-in-motion.gif)](docs/cursor-in-motion.mp4)

[**Watch the full sequence**](docs/cursor-in-motion.mp4) · 22 scenes · 60 seconds · 60 fps

## What's new in 3.5

- **Keep typing through a cut.** Press **Ctrl+X** as you type. Two beads roll together while the third swings up. Press **Ctrl+V** mid-swing and the pair flows into the caret. **Ctrl+A → Ctrl+C → Ctrl+V** also works as one continuous motion.
- **See when Windows is ready.** As **Busy** changes to **Working in background**, the main dot settles on the pointer and the smaller dot keeps orbiting. Switching back preserves its momentum.
- **Navigate with the side buttons.** Back and Forward carry the typing beads through the turn. Typing resumes only after fresh input. Language and Caps Lock changes appear in a small bubble beside the cursor.
- **Tune the follow delay.** Under **Motion**, set how far behind the pointer the extra dots, badges and volume arcs move. The click position stays fixed.
- **Edit audio fades in Premiere Pro.** A rounded diamond marks either end of a fade. It pulls into a circle while you drag. In both Adobe editors, wheel zoom now flows into the Zoom tool’s magnifier.

## After Effects and Premiere Pro

[![Adjusting values, sampling a color and moving a layer in After Effects, then trimming clips, dragging audio fades and zooming in Premiere Pro](docs/adobe-in-motion.gif)](docs/adobe-in-motion.mp4)

[**Watch the Adobe tools**](docs/adobe-in-motion.mp4) · 9 scenes · 25 seconds · 60 fps

After Effects starts at 0:00. Premiere Pro starts at 0:12.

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

![Hold preview with a coral arc around the cursor, the Windows reactions gallery and five mouse gesture controls](docs/interface.png)

Start with an 8 px dot and a coral accent. Adjust the outline in **Color** and compare it on dark, white and checkerboard backgrounds. Open **Motion** to tune timing, bounce and inertia while the preview plays. **Reset** affects only the current tab.

Try **Two states → Text → Unavailable action** and press **Play**. Slow the preview to ¼× to see how the diagonal stroke recedes as the caret returns. The highlights above replay gestures through the Windows renderer.

<details>
<summary>Set up an app profile</summary>

Save a style in **Presets → My presets**. Open **App profiles**, choose an EXE, select the saved preset and click **Assign**. Exclusions take priority. App assignments stay on your computer when you export a preset.

![App profiles with separate presets for After Effects, Premiere Pro and Photoshop](docs/profiles.png)

</details>

## Compatibility and privacy

Browser reactions use Windows signals without an extension. Adobe tool recognition varies by version and panel. If a tool looks wrong, [map its pointer](docs/guide.md#if-the-wrong-tool-appears). Windows may show a static dot over Start and taskbar menus.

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
