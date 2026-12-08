# KeyLens

Use Windows buttons and text fields from your keyboard. KeyLens places small letter labels beside controls in the active window. Type a label to use that control.

Hints stay open after button actions and refresh when controls change. Selecting a text field hides the hints so you can type normally. A keyboard-controlled grid provides a fallback for apps whose controls cannot be detected.

## Set up and run

Requirements: Windows 10 or 11, x64, with [.NET Framework 4.8 or later](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48).

1. Open [Releases](https://github.com/kweethite/keylens/releases/latest) and download `KeyLens-v0.2.0-win-x64.zip` from **Assets**. For later releases, choose the corresponding `win-x64.zip`.
2. Extract the ZIP into a folder you want to keep. The release contains `KeyLens.exe` and `Read me.txt`.
3. Open `KeyLens.exe`. No installer or administrator access is required for normal use.
4. Choose **Open practice window** to try the controls.
5. In the window you want to control, press **Ctrl + Alt + Space**, then type the displayed letter label. Do not hold Ctrl while typing the label.

The app stays in the notification area when you close its guide. **Ctrl + Alt + K** opens help and settings; choose **Quit** there to exit. KeyLens does not add itself to Windows startup. Release builds are currently unsigned.

## Keyboard controls

| Shortcut | Action |
| --- | --- |
| Ctrl + Alt + Space | Show or cancel hints for the active window |
| Ctrl + Alt + G | Open grid mode |
| Ctrl + Alt + K | Open help and settings |
| Label letters | Activate the labeled control |
| Esc | Exit hint or grid mode |
| Backspace | Remove a partially entered label, or go back one grid zoom level |
| F5 | Refresh detected controls while hints are open |
| Space | Switch from hints to grid mode |

In grid mode, type a region's label to zoom in, then press **Enter** to left-click at the crosshair. Arrow keys move the crosshair by one screen pixel; **Shift + arrow keys** move it by ten pixels.

Help and settings lets you choose the main shortcut, Small/Medium/Large hints, and whether hints stay open after button actions. Caption labels sit below minimize, maximize/restore, and close buttons.

## Build your own EXE

Open PowerShell on Windows with Git and .NET Framework 4.8 installed:

```powershell
git clone https://github.com/kweethite/keylens.git
cd keylens
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\bin\KeyLens.exe
```

You can also use GitHub's **Code > Download ZIP**, extract it, and run the build command in the extracted folder. Git is only needed for cloning.

The build uses the C# compiler included in .NET Framework. It does not require Visual Studio, the modern .NET SDK, NuGet packages, or network access after the source and prerequisites are available. `ExecutionPolicy Bypass` applies only to the build PowerShell process.

To build and create a portable ZIP:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Package
```

The EXE is written to `bin\KeyLens.exe`; the ZIP and its SHA-256 checksum are written to `artifacts\`. See [BUILDING.md](BUILDING.md) for prerequisites, testing commands, custom output folders, and troubleshooting.

## How it works

KeyLens uses Windows UI Automation to discover visible, enabled controls in the foreground window. A transparent Windows Forms overlay draws the labels, and a keyboard hook handles label entry while hints are active. Accessibility scans and actions run in short-lived worker processes so a slow target app cannot block the overlay indefinitely.

While hints are open, scans run roughly every two seconds. Existing labels are kept where possible, and refreshing pauses while you type a multi-letter label. The app checks a control's identity and the foreground window before acting. Switching to another app yourself cancels hints.

## Current limits

- Detection depends on each app's accessibility support. Custom graphics, some browser content, games, and remote desktops may need grid mode.
- Only the active window is scanned, with a maximum of 1,500 controls. Off-screen controls need to be scrolled into view.
- Administrator apps, UAC prompts, and the lock screen are outside the supported scope.
- Grid mode supports a single left click; right-clicking and dragging are not implemented.
- Labels use A-Z virtual keys. Some keyboard layouts may need an English layout.

## Local data

Settings are stored in `%LOCALAPPDATA%\KeyLens\settings.xml`. Temporary accessibility requests and results are stored in `%LOCALAPPDATA%\KeyLens\Temp` and removed after each request when possible.

KeyLens does not save ordinary typing, send network requests, or collect analytics. Temporary accessibility metadata can include control names from the window being scanned.

## Source map

| File | Purpose |
| --- | --- |
| `source/Program.cs` | Startup, single-instance handling, worker and test modes |
| `source/Controller.cs` | Shortcuts, hint lifecycle, persistent selections |
| `source/Automation.cs` | UI Automation scanning, activation, worker management |
| `source/Overlay.cs` | Hint layout and drawing |
| `source/Native.cs` | Win32 window, keyboard, and mouse APIs |
| `source/Models.cs` | Settings, targets, labels, and XML messages |
| `source/Windows.cs` | Help/settings and practice windows |
| `source/Tests.cs` | Self-tests and interactive integration tests |

The [user guide](Read%20me.txt) and [verification notes](source/TESTING.txt) describe the remaining controls and test coverage.
