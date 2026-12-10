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
- An Apple Magic Trackpad running the free, open-source **[mac-precision-touchpad](https://github.com/imbushuo/mac-precision-touchpad)** driver by imbushuo. It makes the trackpad appear in Windows as a Precision Touchpad (it shows up in Device Manager as *Apple Precision Touch Device*), and this app reads that driver's touch reports. Install it first and check that two-finger scrolling works on Windows.
  - Other trackpads and drivers (including Magic Utilities) haven't been tested and may report touches differently.
- Synergy, Deskflow or Barrier, already set up and sharing your mouse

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
git clone https://github.com/<your-username>/SynergyTouchpadScroll.git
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

## Credits

- [imbushuo/mac-precision-touchpad](https://github.com/imbushuo/mac-precision-touchpad): the driver that makes the Magic Trackpad a Precision Touchpad on Windows. This app wouldn't be possible without it.

## License

[MIT](LICENSE). Free to use, modify and share.

*Not affiliated with Synergy (Symless), Deskflow, Barrier or Apple.*
