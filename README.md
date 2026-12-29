# hypr Cursor

A small animated pointer for Windows 10 and 11 x64. The dot stretches into a drop when you scroll, splits into three beads when you type and samples the color under the After Effects eyedropper. The click stays exactly where you point.

[**Download for Windows x64**](https://github.com/hyperspace42/hypr-cursor/releases/latest) · [User guide](docs/guide.md) · [Roadmap](docs/roadmap.md) · [Build and test](#build-and-test)

[![The dot turns into a scroll drop, typing beads and a text caret. The After Effects eyedropper samples color and Premiere Pro switches between editing tools.](docs/cursor-in-motion.gif)](docs/cursor-in-motion.mp4)

[Watch the full demo · 1:33 · 60 fps](docs/cursor-in-motion.mp4) · [Compare Soft, Elastic and Precise · 0:21](docs/hypr-motion-profiles.mp4)

## 2.5 · Motion Update

The demo replays gestures through the Windows renderer. Watch how the same shape carries motion from one action to the next.

| Time | What to watch |
| --- | --- |
| 0:00 | **Windows** — Turn a scroll, paste into a text field and move from a resize handle to a window corner. A small orbiting bead trails the pointer while an app is busy. |
| 0:32 | **Browsers** — Open and switch tabs, zoom, reload and let the pointer disappear over full-screen video. |
| 0:39 | **After Effects** — Drag a number one pixel at a time, trim a layer, reorder it and sample a color. The leading bead grows in the direction of a drag. |
| 0:53 | **Premiere Pro** — Switch from a trim to a rolling edit at a cut. Both clips share a single pivot. Compare the markers for Lift, Extract and Insert. |
| 1:05 | **Sleep and wake** — See the idle cycle in a few seconds. |
| 1:08 | **Tool index** — Browse the After Effects and Premiere Pro shapes side by side. |

## Get started

1. Download the [latest Windows x64 ZIP](https://github.com/hyperspace42/hypr-cursor/releases/latest) and extract it to a permanent folder. The executable is unsigned.
2. If an earlier copy is running, choose **Quit** from its tray menu. Run `hypr Cursor.exe`. Your saved settings carry over.
3. Click the tray icon to open settings. Choose English or Russian in the top bar. Closing the window keeps the cursor running.

**Ctrl+Alt+Shift+F** switches between hypr Cursor and your regular pointer. Change or disable the shortcut in **System**.

The app requires .NET Framework 4.8. Install [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) for the full settings window. Basic controls remain available without it.

## Try a transition

![English settings window showing vertical scrolling, the Windows cursor gallery and the shape, halo and shadow controls](docs/interface.png)

Open **Two states**, choose **Text → Paste**, then click **Play**. Slow the preview to ¼× to see a bead slide down the caret and dissolve back into its gradient. Switch to **After Effects** or **Premiere Pro** to compare tools. On the desktop, hypr Cursor detects the active app automatically.

- **Shape & halo** starts with an 8 px dot. Adjust its size on links, change the halo or add a soft shadow. Use **Color** to set the accent and outline, then check contrast on dark, white and checkerboard backgrounds.
- **Motion** plays an example while you adjust timing, bounce and inertia. **Stretch → Others** shows a short movement, then comes to rest. **Reset** affects only the current settings tab.
- **Typing & sleep** starts the typing animation on the fourth character and ends it after a 500 ms pause. The cursor falls asleep after 10 seconds. Adjust each delay independently.
- **Presets** lets you share a style as JSON. Your startup preference, global shortcut and app exclusions stay on your machine.

## Compatibility and privacy

Browser reactions use Windows signals without an extension. Adobe tool recognition varies by version and panel. Version 2.5 keeps recognized tools steady when the mouse stops and treats horizontal handles inside Adobe CEP panels as numeric controls. If a tool looks wrong, [map its pointer](docs/guide.md#if-the-wrong-tool-appears). Windows may show a static dot over Start and taskbar menus.

The typing indicator counts keystrokes. Letter shortcuts can trigger it in some apps. hypr Cursor does not store typed text or read clipboard contents.

In **System**, exclude apps, pause in full-screen games or enable battery saving. **Screen capture** has separate settings for screenshots and video. When they differ, **Win+Shift+S** and **Print Screen** temporarily apply the screenshot setting to any recording in progress. See [capture limitations](docs/guide.md#screen-capture).

## Build and test

See the [development notes](AGENTS.md) for the source layout and motion checks.

The Windows app uses C# and Win32. The settings window uses HTML, CSS and JavaScript. On Windows x64 with .NET Framework 4.8 and Node.js, run these commands from the repository root in PowerShell.

```powershell
.\build.ps1
$test = Start-Process '.\build\hypr Cursor.exe' -ArgumentList '--self-test','build\qa' -WorkingDirectory (Get-Location).Path -Wait -PassThru -WindowStyle Hidden
Get-Content .\build\qa\result.txt
$test.ExitCode
```

The first build downloads Microsoft.Web.WebView2 from NuGet and verifies its SHA-256 checksum. The executable embeds the WebView2 license and notices, and extracts copies alongside the loader.

The self-test needs an interactive Windows session. It uses hidden windows, a separate profile and a temporary registry key. It leaves the desktop pointer and your startup entry unchanged.
