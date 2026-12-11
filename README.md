# Synergy Touchpad Scroll Bridge

**Two-finger trackpad scrolling across Synergy, Deskflow and Barrier: free and open source, with no subscription.**

If a Windows PC with a trackpad (for example an Apple Magic Trackpad) is your Synergy *server*, you've probably noticed that two-finger scrolling works fine on Windows but does nothing once your cursor moves to the other computer (such as a MacBook). Synergy forwards classic mouse-wheel events, but it doesn't pass Windows Precision Touchpad gestures through.

This small tray app fixes that. It watches the trackpad's two-finger movement and, **only while your cursor is on the remote machine**, turns it into ordinary mouse-wheel events, which Synergy forwards as usual.

## Features

- ✅ Two-finger vertical **and** horizontal scrolling on the remote computer
- ✅ Pauses itself automatically when your cursor is back on Windows, so it never doubles up your local scrolling
- ✅ Adjustable scroll speed and smoothness
- ✅ Separate inversion toggles for vertical ("natural") and horizontal scrolling
- ✅ Lives quietly in the system tray
- ✅ Works with **Synergy**, **Deskflow** and **Barrier**

Currently supports two-finger scroll only. Other gestures (pinch, three-finger swipe and so on) may come later if there's interest: open an issue or a pull request.

## Requirements

- Windows 10 or 11 on the computer the trackpad is connected to (the Synergy server)
- An Apple Magic Trackpad connected over **Bluetooth**, using **Apple's own Precision Trackpad driver** (`ApplePrecisionTrackpadBluetooth`, version 6.1.8000.6). It's free and comes from Apple: see [Installing Apple's trackpad driver](#installing-apples-trackpad-driver) below. In Device Manager it shows up as **Apple Bluetooth Precision Trackpad**.
  - This app reads that driver's touch data directly. Other drivers (Magic Utilities, the open-source mac-precision-touchpad driver) haven't been tested and may send touches in a different format.
- Synergy, Deskflow or Barrier, already set up and sharing your mouse

## Installing Apple's trackpad driver

Apple doesn't offer this driver as a separate download: it's inside the **Boot Camp 6.1.19** update for Windows. You don't need a Mac running Windows to use it. The update file is just a container, and you only install the one trackpad driver from inside it. *This project doesn't redistribute Apple's driver files, so get them from Apple.*

1. **If you use Magic Utilities, uninstall it first** (Settings → Apps), then restart. Two trackpad drivers will conflict.
2. **Pair the Magic Trackpad over Bluetooth before installing the driver.** On some Windows 11 PCs, pairing with the driver already installed connects for a moment and then drops. If that happens, remove the driver in Device Manager, pair, then install it again.
3. Install [7-Zip](https://www.7-zip.org).
4. Download Apple's Boot Camp 6.1.19 update, `AppleBcUpdate.exe`, from Apple's own download server:
   `https://swcdn.apple.com/content/downloads/03/60/041-96205/61hhcnj7q5dxosc171ytixty20vuqg0r0n/AppleBcUpdate.exe`
   - **Don't run it.** Right-click → **7-Zip → Extract to "AppleBcUpdate\\"**.
   - If that link ever stops working, [Brigadier](https://github.com/timsutton/brigadier) downloads Boot Camp packages directly from Apple, and on an Intel Mac, **Boot Camp Assistant → Action → Download Windows Support Software** gets them too.
5. In the extracted folder, open `ApplePrecisionTrackpadBluetooth`, right-click **`ApplePrecisionTrackpadBluetooth.inf` → Install**. (Or, in an admin Command Prompt: `pnputil /add-driver ApplePrecisionTrackpadBluetooth.inf /install`.)
6. Open **Device Manager → Human Interface Devices** and check that **Apple Bluetooth Precision Trackpad** is listed. Then go to **Settings → Bluetooth & devices → Touchpad** and check that two-finger scrolling works in Windows before you run this app.

## Install

1. Go to the [Releases](../../releases) page and download `SynergyTouchpadScroll.exe`. It's self-contained, so you don't need to install .NET.
2. Put it anywhere you like and run it.
3. *(Optional)* To start it with Windows, press `Win + R`, type `shell:startup`, and put a shortcut to the .exe in that folder.

Windows SmartScreen may warn you because the app isn't code-signed. Click **More info → Run anyway**, or build it yourself from source (below).

## Usage

The settings window opens on first launch. Close it or click **Hide to System Tray**, and the app keeps running in the tray. Double-click the tray icon to bring the settings back, or right-click → **Exit** to quit.

| Setting | What it does |
|---|---|
| Enable Touchpad Scroll Bridge | Master on/off switch |
| Invert Vertical Scroll | Flip up/down ("natural" scrolling) |
| Invert Horizontal Scroll | Flip left/right |
| Scroll Speed | How far the page moves per finger movement |
| Smoothness | Smaller, more frequent scroll steps (smooth) vs. larger, chunkier ones (classic wheel clicks) |
| Force Active on Windows too | Skip auto-pause and always convert. Useful for troubleshooting. |

Settings are saved to `%APPDATA%\SynergyTouchpadScroll\settings.json`.

## How it works

1. The app registers for raw input from the touchpad (HID usage page `0x0D`, usage `0x05`) and reads each contact's position from the touchpad report.
2. It decides you're "on the remote machine" when the Windows cursor is hidden (Synergy hides it when you cross over) or when the Synergy/Deskflow/Barrier window is in the foreground.
3. When exactly two fingers are down, it tracks how far their midpoint moves and sends that as mouse-wheel events with `SendInput`. Synergy then forwards them to the other computer.

## Troubleshooting

- **Nothing happens on the remote machine.** Check that the status in the settings window shows **ACTIVE** when your cursor is on the other computer. If it stays on *Paused*, try the **Force Active** option to confirm the scrolling itself works.
- **Status is ACTIVE but there's no scrolling.** Your trackpad may not be reporting as a Precision Touchpad, or it may use a different report layout. Please open an issue with your trackpad model and driver.
- **Scrolling happens twice.** Make sure only one copy is running (the app now blocks a second copy).

## Build from source

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download) on Windows.

```powershell
git clone https://github.com/MichaelNdudim/SynergyTouchpadScroll.git
cd SynergyTouchpadScroll
dotnet run --project src

# or build a standalone .exe:
dotnet publish src -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
```

## Contributing

Issues and pull requests are welcome, especially:

- Support for more gestures (pinch-to-zoom, three-finger swipes)
- Support for other trackpads and drivers
- A proper tray icon

## License

[MIT](LICENSE). Free to use, modify and share.

*Not affiliated with Synergy (Symless), Deskflow, Barrier or Apple.*
