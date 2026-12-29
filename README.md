# hypr Cursor

An animated cursor for Windows 10 and 11. One dot stretches into a drop as you scroll, splits into three beads as you type and picks up the color under the After Effects eyedropper. The click stays exactly where you point.

[**Download 3.1 for Windows x64**](https://github.com/hyperspace42/hypr-cursor/releases/download/v3.1.0/hypr-Cursor-3.1.0-Windows-x64.zip) · [Release notes](https://github.com/hyperspace42/hypr-cursor/releases/latest) · [User guide](docs/guide.md) · [Build and test](#build-and-test)

[![Watch hypr Cursor in motion. The pointer changes shape as you select text, move windows and edit in After Effects and Premiere Pro.](docs/cursor-in-motion.gif)](docs/cursor-in-motion.mp4)

[**Watch the highlights** · 40 seconds · 60 fps](docs/cursor-in-motion.mp4)

Windows at 0:00 · After Effects at 0:21 · Premiere Pro at 0:30

## 3.1 · Fluid Motion

- **Change direction mid-gesture.** Reverse a resize or switch between Slip and Slide in Premiere Pro. The next shape picks up the movement of the previous one. Quick changes settle sooner.
- **Click in quick succession.** Overlapping waves respond to each other. When Windows finishes loading, the moving bead settles back into the dot. Browser reloads keep their familiar arc.
- **[Replay the last 10 seconds](docs/guide.md#cursor-replay).** Enable **Cursor replay** from the tray, then slow down a transition or step through it frame by frame. Recording is off by default and stays in memory until you save or discard it.

## What you can do

- **Select text.** The caret compresses when you press the left mouse button and stays straight as you drag. Move selected text over a blocked target and the caret opens into a ring. Drag back and the ring narrows into the caret again.
- **Save and move.** Press **Ctrl+S** over the dot to pull in a bead of color. Drag a window by its title bar and four dots take the weight, then spring back together on release.
- **Switch tools.** The Zoom tool has a persistent magnifier. Wheel zoom keeps the smaller dot. In After Effects and Premiere Pro, the cursor follows the direction of a rotation, a pen drag or a timeline edit.
- **Use a different style in each app.** Assign a preset to an executable in **Presets → App profiles**. The style follows the window under the pointer. Other apps keep your global style.
- **Choose when to update.** Under **System → Updates**, check for a stable GitHub release or let the app check daily. **Update and restart** verifies the download and replaces the portable app in place. You can turn automatic checks off.

## Get started

1. Extract the [Windows x64 ZIP](https://github.com/hyperspace42/hypr-cursor/releases/latest) to a permanent folder. If an earlier version is running, choose **Quit** from its tray menu before replacing the file. Your saved settings carry over.
2. Run `hypr Cursor.exe` and click its tray icon. New installs open in Russian. Choose **English** in the top bar next to the theme button.
3. Press **Ctrl+Alt+Shift+F** to switch between hypr Cursor and your regular pointer. Change or disable the shortcut in **System**. Closing the settings window leaves the cursor running.

The portable executable is unsigned. It requires .NET Framework 4.8. Install [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) for the full settings window. Basic controls remain available without it.

## Make it yours

![English settings with an enlarged typing preview, Windows cursor gallery and shape, halo and shadow controls](docs/interface.png)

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
