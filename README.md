# Synergy Magic Trackpad Bridge

**Real Magic Trackpad scrolling and gestures across Synergy, Deskflow and Barrier: free and open source, with no subscription.**

If a Windows PC with an Apple Magic Trackpad is your Synergy *server*, you've probably noticed that two-finger scrolling works fine on Windows but does nothing once your cursor moves to your Mac. Synergy forwards cursor movement, clicks and classic mouse-wheel events, but it drops Windows Precision Touchpad scrolling and multi-touch gestures.

This small tray app fixes that. It reads the trackpad's raw multi-touch data on Windows and, **only while your cursor is on the Mac**, sends your scrolling and gestures across. Native Windows scrolling is never touched.

## Two modes

| | **Mac Companion mode** (recommended) | **Wheel fallback mode** |
|---|---|---|
| Needs anything on the Mac? | Yes: the small `mac_receiver.py` script | No |
| Scrolling | Through Synergy by default (same feel as fallback), or pixel-precise | Mouse-wheel steps, forwarded by Synergy |
| Pinch-to-zoom, 3-finger swipes | ✅ | ❌ |
| Works with a non-Mac client | ❌ | ✅ |

## Features

- **Auto-pause on Windows.** Detects whether your cursor is on Windows or the Mac, so local scrolling is never doubled.
- **Pixel-precise scrolling** calibrated to real finger travel, with an optional acceleration curve: slow movements for reading, fast flicks to jump.
- **Momentum.** The page keeps gliding after you lift your fingers, with adjustable length.
- **Gestures** (Companion mode):
  - 2-finger pinch to zoom (`Cmd +` / `Cmd -`)
  - 3-finger swipe left/right to switch Spaces
  - 3-finger swipe up/down for Mission Control / App Exposé
- **Tray app with live settings.** Changes apply instantly.
- **Start with Windows**, optionally minimized to the tray.
- Works with **Synergy**, **Deskflow** and **Barrier**.

## Requirements

- Windows 10 or 11 on the PC the trackpad is paired with (the Synergy server)
- An Apple Magic Trackpad connected over **Bluetooth**, using **Apple's own Precision Trackpad driver** (`ApplePrecisionTrackpadBluetooth`, version 6.1.8000.6). It's free and comes from Apple: see [Installing Apple's trackpad driver](#installing-apples-trackpad-driver) below. In Device Manager it shows up as **Apple Bluetooth Precision Trackpad**.
  - This app reads that driver's touch data directly. Other drivers (Magic Utilities, the open-source mac-precision-touchpad driver) haven't been tested and may send touches in a different format.
- Synergy, Deskflow or Barrier, already sharing your mouse
- For Companion mode: a Mac with Python 3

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

## Setup

### 1. Windows (the PC with the trackpad)

1. Download `SynergyTouchpadScroll.exe` from the [Releases](../../releases) page. It's self-contained, so you don't need to install .NET.
2. Run it. Because the app isn't code-signed yet, Windows may show **"Windows protected your PC"** with **Unknown publisher**. Click **More info**, then **Run anyway**. Or, before opening it, right-click the exe → **Properties** → tick **Unblock** → **OK**. You only need to do this once per download.
3. For Companion mode, allow the Mac to connect through the firewall. Run this in an **admin** Command Prompt, using your Mac's IP address:
   ```cmd
   netsh advfirewall firewall add rule name="Synergy Magic Trackpad Bridge" dir=in action=allow protocol=TCP localport=54321 remoteip=YOUR_MAC_IP profile=private
   ```
   `remoteip` and `profile=private` limit the rule to your Mac on your home network. Without them, any device on any network could reach the port.

### 2. Mac (the Synergy client), for Companion mode

1. Install the Quartz bindings:
   ```bash
   pip3 install pyobjc-framework-Quartz
   ```
2. In `macos/mac_receiver.py`, set `WINDOWS_SERVER_IP` to your Windows PC's IP address, then run:
   ```bash
   python3 macos/mac_receiver.py
   ```
3. Give **Terminal** (or `python3`) Accessibility permission: **System Settings → Privacy & Security → Accessibility**.
4. Click **Test Mac Connection** in the Windows app. Your Mac should open Mission Control and scroll slightly.

## Settings

Open the settings by double-clicking the tray icon. Right-click the icon → **Exit** to quit.

| Setting | What it does |
|---|---|
| Enable Touchpad Bridge | Master on/off switch |
| Use Mac TCP Pixel Companion | Companion mode on; off = wheel fallback mode |
| Scroll through Synergy | Companion mode only. On (default): scrolling goes through Synergy exactly like fallback mode, and TCP carries only gestures. Off: 1:1 pixel scrolling sent to the Mac script |
| TCP Bridge Port | Port the Mac connects to (default `54321`; restart the app after changing it) |
| Invert Vertical / Horizontal Scroll | Flip scroll directions |
| Scroll Sensitivity | How far the page moves per finger movement |
| Dynamic Scroll Acceleration | Gentle when slow, faster when you flick (pixel scrolling only) |
| Momentum / Coasting Length | Glide after lifting your fingers, and for how long |
| 3-Finger Swipes / Pinch-to-Zoom | Turn each gesture on or off |
| Start Minimized | Open straight to the tray instead of showing this window |
| Start with Windows | Launch automatically at sign-in, minimized |
| Only allow Mac at IP | Refuse companion connections from any other device (blank = allow any) |
| Force Active on Windows too | Skip auto-pause (troubleshooting) |

Settings are saved to `%APPDATA%\SynergyTouchpadScroll\settings.json` and carry over when you update or move the `.exe`. "Start with Windows" is stored in your user startup list. You can also turn it off from Task Manager's **Startup apps** tab.

## Troubleshooting

- **Status stays on "Paused" when the cursor is on the Mac.** Try **Force Active** to confirm scrolling works at all, and open an issue if detection fails with your Synergy version.
- **"Waiting for mac_receiver.py".** Make sure the script is running on the Mac, `WINDOWS_SERVER_IP` is right, and the firewall rule above exists.
- **"Rejected connection from…".** The Mac's IP doesn't match **Only allow Mac at IP**. Macs sometimes get a new IP: update the setting, or reserve an address for the Mac in your router.
- **"TCP Server Error".** Another program is using the port. Pick a different port, restart the app, and update the Mac script and firewall rule to match.
- **"Windows protected your PC" / "Unknown publisher".** This is SmartScreen warning about an unsigned download, not a problem with the app. Click **More info → Run anyway**, or unblock the file in its Properties (see [Setup](#1-windows-the-pc-with-the-trackpad)).
- **"Already running".** Only one copy can run at once. Look for the icon in the system tray (it may be under the **^** arrow).

## Build from source

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download) on Windows.

```powershell
git clone https://github.com/MichaelNdudim/SynergyTouchpadScroll.git
cd SynergyTouchpadScroll
dotnet run --project src

# standalone .exe:
dotnet publish src -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
```

## License

[MIT](LICENSE). Free to use, modify and share.

*Not affiliated with Synergy (Symless), Deskflow, Barrier or Apple.*
