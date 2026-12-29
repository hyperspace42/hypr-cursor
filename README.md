# hypr Cursor

An animated dot for Windows 10 and 11 x64. It stretches as you move, leans into a scroll, and turns into three bouncing dots as you type. The center of the dot stays on the click target.

[**Download for Windows**](https://github.com/hyperspace42/hypr-cursor/releases/latest) · [User guide](docs/guide.md) · [Roadmap](docs/roadmap.md) · [Build and test](#build-and-test)

[![hypr Cursor in motion. Watch the dot turn after scrolling, merge into a text caret, resize a window, switch between loading states, and change a blocked drop into a copy. The demo also shows the After Effects eyedropper and Premiere Pro editing tools.](docs/cursor-in-motion.gif)](docs/cursor-in-motion.mp4)

[Watch the 28-second demo at 60 fps](docs/cursor-in-motion.mp4) · [Compare the three motion profiles](docs/hypr-motion-profiles.mp4)

## Get started

1. Download the archive ending in `Windows-x64.zip` from [Releases](https://github.com/hyperspace42/hypr-cursor/releases) and extract it to a permanent folder.
2. If an older copy is running, choose **Quit** from its tray menu. Then run `hypr Cursor.exe`.
3. Click the tray icon to open settings. Closing the window keeps the cursor running.

**Ctrl+Alt+Shift+F** switches between hypr Cursor and your regular pointer. Change or disable the shortcut in **System**.

On a fresh install, the 8 px dot grows to 110% on links. The typing animation starts on the fourth character and ends after a 500 ms pause. The cursor falls asleep after 10 seconds. Upgrades keep your saved settings.

Choose **English** or **Русский** next to the theme button in the top bar. New installations start in English. Upgrades keep Russian if your existing settings have no language preference.

The app requires .NET Framework 4.8. Install [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) for the full settings window. Basic controls remain available without it.

## Preview a transition

![The Windows preview with a dark backdrop, cursor states below and shape and halo controls on the right](docs/interface.png)

Choose a state below the preview, or open **Two states** to loop a pair at 1×, ½× or ¼× speed. Try **Text → Paste** to see a bead slide down the gradient caret. Choose **Window edge → Resize** to watch the dots turn a corner, or **Unavailable action → Drag to copy** to see the slash become a plus.

- **Shape** and **Color** — Tune the dot, trail, halo and outline. Test contrast against dark, white and checkerboard backgrounds.
- **Motion** — Adjust a slider to see its effect on a looping preview. Choose After Effects or Premiere Pro and switch between **Before** and **After** to compare six experimental transitions. These variations run only in the preview.
- **Typing & sleep** — Set the keystroke threshold, start delay and timeout after the last key. Preview the full sleep and wake cycle.
- **Presets** — Share a style as a JSON file. Your startup preference, global shortcut and app exclusions stay on your machine.

## Where it works

| Context | Examples |
| --- | --- |
| Windows | Link hover, text editing, resizing, scroll direction, long press and idle motion |
| Browsers | Tab shortcuts, zoom, page loading and full-screen video, using Windows signals without an extension |
| After Effects | 50 previews, including layer edges, reordering and the eyedropper with a live color sample |
| Premiere Pro | 75 previews, including razor, trim, slip, slide and timeline zoom |

Adobe tool detection varies by version. You can [map an unrecognized pointer](docs/guide.md#if-the-wrong-tool-appears) in the app. In the Start menu and taskbar menus, hypr Cursor uses a static dot and leaves your saved Windows pointer scheme intact.

## Privacy and capture

The typing animation counts keystrokes. It can also react to repeated letter shortcuts. The app does not save typed text or read clipboard contents.

In **System**, exclude apps, pause in full-screen games or enable battery saving. Under **Screen capture**, choose whether to hide the pointer and click ripples in screenshots and recordings. When the two settings differ, **Win + Shift + S** or **Print Screen** briefly switches to the screenshot setting. This also affects any recording in progress. See [capture limitations](docs/guide.md#screen-capture).

## Build and test

The main branch contains **2.5 · Motion Update**. The download link points to the latest published release. See the [development notes](AGENTS.md) for the source layout and motion checks.

The Windows app uses C# and Win32. The settings window uses HTML, CSS and JavaScript. On Windows x64 with .NET Framework 4.8 and Node.js, run these commands from the repository root in PowerShell.

```powershell
.\build.ps1
$test = Start-Process '.\build\hypr Cursor.exe' -ArgumentList '--self-test','build\qa' -WorkingDirectory (Get-Location).Path -Wait -PassThru -WindowStyle Hidden
Get-Content .\build\qa\result.txt
$test.ExitCode
```

The first build downloads Microsoft.Web.WebView2 from NuGet and verifies its SHA-256 checksum. The executable embeds the WebView2 license and notices, and extracts copies alongside the loader.

The self-test needs an interactive Windows session. It uses hidden windows, a separate profile and a temporary registry key. It leaves the desktop pointer and your startup entry unchanged.
