using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SynergyTouchpadScroll;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Only one copy may run: two copies would double every scroll and
        // fight over the TCP port.
        using var mutex = new System.Threading.Mutex(true, "SynergyTouchpadScroll_SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            MessageBox.Show("Synergy Magic Trackpad Bridge is already running. Look for it in the system tray.",
                "Already running", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        bool startMinimized = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        // If "Start with Windows" is on but the .exe has moved, point the
        // startup entry at the new location so it keeps working.
        StartupManager.RefreshPathIfEnabled();

        Application.Run(new TrayAppContext(startMinimized));
    }
}

public class TrayAppContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly TouchpadBridge _bridge;
    private readonly SettingsForm _settingsForm;

    public TrayAppContext(bool forceMinimized)
    {
        var settings = AppSettings.Load();
        _bridge = new TouchpadBridge(settings);
        _settingsForm = new SettingsForm(settings, _bridge);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Settings...", null, (_, _) => ShowSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());

        _trayIcon = new NotifyIcon
        {
            Icon = AppIcon.Get(),
            Text = "Synergy Magic Trackpad Bridge",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ShowSettings();

        if (!forceMinimized && !settings.StartMinimized)
            ShowSettings();
    }

    private void ShowSettings()
    {
        if (!_settingsForm.Visible)
            _settingsForm.Show();
        _settingsForm.Activate();
    }

    private void ExitApp()
    {
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _bridge.Dispose();
        Application.Exit();
    }
}

public class TouchpadBridge : NativeWindow, IDisposable
{
    private const int WM_INPUT = 0x00FF;
    private const uint RIDEV_INPUTSINK = 0x00000100;
    private const uint RID_INPUT = 0x10000003;
    private const uint RIM_TYPEHID = 2;

    // Magic Trackpad 2 physical hardware constants from Apple Boot Camp HID descriptor:
    // Surface: 160.0mm x 114.9mm | Logical range: 7612 x 5065 (~47.6 counts per millimeter)
    private const double CountsPerMillimeter = 47.6;
    private const double SwipeThresholdMm = 18.0;  // 18mm 3-finger swipe triggers Space/Mission Control
    private const double PinchThresholdMm = 11.0;  // 11mm finger spread triggers Cmd+/Cmd-

    private readonly AppSettings _settings;
    private readonly System.Windows.Forms.Timer _inertiaTimer;

    private TcpListener? _tcpServer;
    private TcpClient? _connectedMac;
    private NetworkStream? _macStream;
    private readonly object _netLock = new();

    private bool _isTracking2 = false;
    private double _lastMidX = 0;
    private double _lastMidY = 0;
    private double _lastPinchDist = 0;
    private double _pinchAccumMm = 0;
    private double _subPixelX = 0;
    private double _subPixelY = 0;
    private double _accumWheelX = 0;
    private double _accumWheelY = 0;

    private bool _isTracking3 = false;
    private double _start3X = 0;
    private double _start3Y = 0;
    private bool _gestureFired3 = false;

    // Velocity in millimeters per 16ms frame
    private double _velMmX = 0;
    private double _velMmY = 0;
    private long _lastTouchTicks = 0;
    private bool _isCoasting = false;

    // Pixel mode sends scrolls to the Mac script; otherwise scrolls go through
    // Synergy as wheel steps (and TCP, if on, carries only gestures).
    private bool UsePixelScroll => _settings.UseMacCompanion && !_settings.ScrollThroughSynergy;

    public string CurrentStatus { get; private set; } = "Paused (Cursor on Windows)";
    public bool IsActiveOnRemote { get; private set; } = false;
    public int PacketsSentCount { get; private set; } = 0;
    public string LastLinkInfo { get; private set; } = "Starting TCP server...";

    public TouchpadBridge(AppSettings settings)
    {
        _settings = settings;
        CreateHandle(new CreateParams());

        _inertiaTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _inertiaTimer.Tick += OnInertiaTick;

        var rid = new RAWINPUTDEVICE[]
        {
            new RAWINPUTDEVICE
            {
                usUsagePage = 0x0D,
                usUsage = 0x05,
                dwFlags = RIDEV_INPUTSINK,
                hwndTarget = this.Handle
            }
        };
        RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
        StartTcpServer();
    }

    private void StartTcpServer()
    {
        try
        {
            _tcpServer = new TcpListener(IPAddress.Any, _settings.TcpPort);
            _tcpServer.Start();
            LastLinkInfo = $"Listening on TCP port {_settings.TcpPort} (Waiting for Mac...)";
            Task.Run(AcceptMacLoop);
        }
        catch (Exception ex)
        {
            LastLinkInfo = $"TCP Server Error: {ex.Message}";
        }
    }

    private async Task AcceptMacLoop()
    {
        while (_tcpServer != null)
        {
            try
            {
                var client = await _tcpServer.AcceptTcpClientAsync();

                // If a Mac IP is set, refuse anything else on the network so a
                // stray device can't take over the link.
                string allowedIp = _settings.MacIpAddress.Trim();
                if (allowedIp.Length > 0 && IPAddress.TryParse(allowedIp, out var allowed))
                {
                    var remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
                    if (remote == null || !remote.MapToIPv4().Equals(allowed.MapToIPv4()))
                    {
                        LastLinkInfo = $"Rejected connection from {remote} (only {allowedIp} allowed)";
                        client.Dispose();
                        continue;
                    }
                }

                client.NoDelay = true;
                lock (_netLock)
                {
                    _macStream?.Dispose();
                    _connectedMac?.Dispose();
                    _connectedMac = client;
                    _macStream = client.GetStream();
                }
                LastLinkInfo = $"CONNECTED to MacBook ({client.Client.RemoteEndPoint})";
            }
            catch
            {
                break;
            }
        }
    }

    public void SendTestPacket()
    {
        SendToMac("G|MISSION_CTRL");
        SendToMac("S|0|-40");
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_INPUT)
            ProcessRawInput(m.LParam);
        base.WndProc(ref m);
    }

    private bool CheckIsOnMacBook()
    {
        if (_settings.AlwaysActiveOverride) return true;

        CURSORINFO ci = new CURSORINFO { cbSize = Marshal.SizeOf(typeof(CURSORINFO)) };
        if (GetCursorInfo(out ci) && (ci.flags & 0x00000001) == 0)
            return true;

        IntPtr hwnd = GetForegroundWindow();
        if (hwnd != IntPtr.Zero)
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != 0)
            {
                try
                {
                    string procName = Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant();
                    if (procName.Contains("synergy") || procName.Contains("deskflow") || procName.Contains("barrier"))
                        return true;
                }
                catch { }
            }
        }

        return false;
    }

    private void SendToMac(string payload)
    {
        lock (_netLock)
        {
            if (_macStream == null)
            {
                LastLinkInfo = $"Waiting for mac_receiver.py on port {_settings.TcpPort}...";
                return;
            }
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(payload + "\n");
                _macStream.Write(bytes, 0, bytes.Length);
                PacketsSentCount++;
                LastLinkInfo = $"Connected | Packets sent: {PacketsSentCount}";
            }
            catch
            {
                _macStream = null;
                LastLinkInfo = "MacBook disconnected (waiting to reconnect...)";
            }
        }
    }

    private double MillimetersToMacPoints(double deltaMm, double speedMmPerFrame)
    {
        // Base scale: at 55% sensitivity, 1mm of finger movement = ~11 macOS points
        double baseGain = 2.0 + (_settings.ScrollSpeed / 100.0) * 16.5;

        // Dynamic acceleration curve: sub-millimeter movements stay gentle for reading,
        // while fast flicks ramp up smoothly like macOS MultitouchSupport
        double accelFactor = 1.0;
        if (_settings.AccelerationEnabled)
        {
            double absSpeed = Math.Abs(speedMmPerFrame);
            accelFactor = 0.65 + Math.Min(2.4, Math.Pow(absSpeed * 1.15, 1.35));
        }

        return deltaMm * baseGain * accelFactor;
    }

    private void StopCoasting()
    {
        _isCoasting = false;
        _inertiaTimer.Stop();
        _velMmX = 0;
        _velMmY = 0;
    }

    private void OnInertiaTick(object? sender, EventArgs e)
    {
        if (!_isCoasting || !_settings.Enabled || !_settings.InertiaEnabled || !CheckIsOnMacBook())
        {
            StopCoasting();
            return;
        }

        double friction = 0.85 + (_settings.InertiaStrength / 100.0) * 0.125;
        _velMmX *= friction;
        _velMmY *= friction;

        if (Math.Abs(_velMmX) < 0.03 && Math.Abs(_velMmY) < 0.03)
        {
            StopCoasting();
            return;
        }

        if (UsePixelScroll)
        {
            _subPixelX += MillimetersToMacPoints(_velMmX, _velMmX);
            _subPixelY += MillimetersToMacPoints(_velMmY, _velMmY);

            int px = (int)Math.Truncate(_subPixelX);
            int py = (int)Math.Truncate(_subPixelY);
            _subPixelX -= px;
            _subPixelY -= py;

            if (px != 0 || py != 0)
                SendToMac($"S|{px}|{py}");
        }
        else
        {
            _accumWheelX += _velMmX * CountsPerMillimeter;
            _accumWheelY += _velMmY * CountsPerMillimeter;
            FlushFallbackWheelScroll();
        }
    }

    private void FlushFallbackWheelScroll()
    {
        double pixelsPer120 = 520.0 - (_settings.ScrollSpeed * 4.4);
        int emittedDelta = Math.Max(60, _settings.Smoothness);
        double threshold = pixelsPer120 * (Math.Max(60, _settings.Smoothness) / 120.0);

        while (Math.Abs(_accumWheelY) >= threshold)
        {
            int step = _accumWheelY > 0 ? emittedDelta : -emittedDelta;
            SendWheel(step, horizontal: false);
            _accumWheelY -= (_accumWheelY > 0 ? threshold : -threshold);
        }

        while (Math.Abs(_accumWheelX) >= threshold)
        {
            int step = _accumWheelX > 0 ? emittedDelta : -emittedDelta;
            // Windows' horizontal wheel runs opposite to the Mac's, so flip it
            // to match the direction pixel mode uses.
            SendWheel(-step, horizontal: true);
            _accumWheelX -= (_accumWheelX > 0 ? threshold : -threshold);
        }
    }
    private void ProcessRawInput(IntPtr hRawInput)
    {
        if (!_settings.Enabled)
        {
            CurrentStatus = "Disabled";
            IsActiveOnRemote = false;
            StopCoasting();
            return;
        }
        bool onMac = CheckIsOnMacBook();
        IsActiveOnRemote = onMac;
        CurrentStatus = onMac
            ? (UsePixelScroll ? "ACTIVE (1:1 Mac Pixel Mode)"
               : _settings.UseMacCompanion ? "ACTIVE (Synergy Scroll + Mac Gestures)"
               : "ACTIVE (Synergy Wheel Fallback)")
            : "Paused (Cursor on Windows)";
        if (!onMac)
        {
            _isTracking2 = false;
            _isTracking3 = false;
            _subPixelX = 0;
            _subPixelY = 0;
            _accumWheelX = 0;
            _accumWheelY = 0;
            StopCoasting();
            return;
        }
        uint dwSize = 0;
        uint headerSize = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
        GetRawInputData(hRawInput, RID_INPUT, IntPtr.Zero, ref dwSize, headerSize);
        if (dwSize == 0) return;
        IntPtr buffer = Marshal.AllocHGlobal((int)dwSize);
        try
        {
            if (GetRawInputData(hRawInput, RID_INPUT, buffer, ref dwSize, headerSize) != dwSize)
                return;
            var header = (RAWINPUTHEADER)Marshal.PtrToStructure(buffer, typeof(RAWINPUTHEADER))!;
            if (header.dwType != RIM_TYPEHID) return;
            int hSize = (int)headerSize;
            uint hidSize = (uint)Marshal.ReadInt32(buffer, hSize);
            IntPtr rawDataPtr = IntPtr.Add(buffer, hSize + 8);
            if (hidSize < 47) return;
            byte[] report = new byte[hidSize];
            Marshal.Copy(rawDataPtr, report, 0, (int)hidSize);
            if (report[0] != 0x05) return;
            var fingers = new List<(double x, double y)>(5);
            for (int slot = 0; slot < 5; slot++)
            {
                int offset = 2 + (slot * 9);
                ushort sx = BitConverter.ToUInt16(report, offset + 1);
                ushort sy = BitConverter.ToUInt16(report, offset + 3);
                if (sx != 0 || sy != 0)
                    fingers.Add((sx, sy));
            }
            if (fingers.Count == 2)
            {
                _isTracking3 = false;
                if (_isCoasting) StopCoasting();
                double midX = (fingers[0].x + fingers[1].x) / 2.0;
                double midY = (fingers[0].y + fingers[1].y) / 2.0;
                double pdx = fingers[1].x - fingers[0].x;
                double pdy = fingers[1].y - fingers[0].y;
                double dist = Math.Sqrt((pdx * pdx) + (pdy * pdy));
                long now = Environment.TickCount64;
                if (!_isTracking2)
                {
                    _isTracking2 = true;
                    _lastMidX = midX;
                    _lastMidY = midY;
                    _lastPinchDist = dist;
                    _pinchAccumMm = 0;
                    _lastTouchTicks = now;
                    _subPixelX = 0;
                    _subPixelY = 0;
                    _accumWheelX = 0;
                    _accumWheelY = 0;
                    _velMmX = 0;
                    _velMmY = 0;
                    return;
                }
                double dx = midX - _lastMidX;
                double dy = midY - _lastMidY;
                double dDist = dist - _lastPinchDist;
                _lastMidX = midX;
                _lastMidY = midY;
                _lastPinchDist = dist;
                if (Math.Abs(dx) > 1000 || Math.Abs(dy) > 1000) return;
                // 1. Calibrated Pinch-to-Zoom (11mm threshold)
                if (_settings.UseMacCompanion && _settings.EnablePinchZoom && Math.Abs(dDist) > Math.Max(Math.Abs(dx), Math.Abs(dy)) * 1.4)
                {
                    _pinchAccumMm += (dDist / CountsPerMillimeter);
                    if (_pinchAccumMm >= PinchThresholdMm)
                    {
                        SendToMac("G|ZOOM_IN");
                        _pinchAccumMm = 0;
                    }
                    else if (_pinchAccumMm <= -PinchThresholdMm)
                    {
                        SendToMac("G|ZOOM_OUT");
                        _pinchAccumMm = 0;
                    }
                    return;
                }
                // 2. Physical Millimeter Calibrated Two-Finger Scroll
                int dirV = _settings.InvertVertical ? -1 : 1;
                int dirH = _settings.InvertHorizontal ? 1 : -1;
                double moveMmX = (dx / CountsPerMillimeter) * dirH;
                double moveMmY = (dy / CountsPerMillimeter) * dirV;
                double dt = Math.Max(4.0, now - _lastTouchTicks);
                _lastTouchTicks = now;
                double frameScale = 16.0 / dt;
                _velMmX = (_velMmX * 0.55) + (moveMmX * frameScale * 0.45);
                _velMmY = (_velMmY * 0.55) + (moveMmY * frameScale * 0.45);
                if (UsePixelScroll)
                {
                    _subPixelX += MillimetersToMacPoints(moveMmX, _velMmX);
                    _subPixelY += MillimetersToMacPoints(moveMmY, _velMmY);
                    int px = (int)Math.Truncate(_subPixelX);
                    int py = (int)Math.Truncate(_subPixelY);
                    _subPixelX -= px;
                    _subPixelY -= py;
                    if (px != 0 || py != 0)
                        SendToMac($"S|{px}|{py}");
                }
                else
                {
                    _accumWheelX += dx * dirH;
                    _accumWheelY += dy * dirV;
                    FlushFallbackWheelScroll();
                }
            }
            else if (fingers.Count == 3 && _settings.UseMacCompanion && _settings.EnableThreeFingerSwipes)
            {
                _isTracking2 = false;
                if (_isCoasting) StopCoasting();
                double midX = (fingers[0].x + fingers[1].x + fingers[2].x) / 3.0;
                double midY = (fingers[0].y + fingers[1].y + fingers[2].y) / 3.0;
                if (!_isTracking3)
                {
                    _isTracking3 = true;
                    _start3X = midX;
                    _start3Y = midY;
                    _gestureFired3 = false;
                    return;
                }
                if (!_gestureFired3)
                {
                    double swipeMmX = (midX - _start3X) / CountsPerMillimeter;
                    double swipeMmY = (midY - _start3Y) / CountsPerMillimeter;
                    if (Math.Abs(swipeMmX) >= SwipeThresholdMm && Math.Abs(swipeMmX) > Math.Abs(swipeMmY) * 1.3)
                    {
                        SendToMac(swipeMmX > 0 ? "G|SPACE_LEFT" : "G|SPACE_RIGHT");
                        _gestureFired3 = true;
                    }
                    else if (Math.Abs(swipeMmY) >= SwipeThresholdMm && Math.Abs(swipeMmY) > Math.Abs(swipeMmX) * 1.3)
                    {
                        SendToMac(swipeMmY < 0 ? "G|MISSION_CTRL" : "G|APP_EXPOSE");
                        _gestureFired3 = true;
                    }
                }
            }
            else
            {
                if (_isTracking2 && _settings.InertiaEnabled && !_isCoasting)
                {
                    long timeSinceMove = Environment.TickCount64 - _lastTouchTicks;
                    if (timeSinceMove < 75 && (Math.Abs(_velMmX) > 0.14 || Math.Abs(_velMmY) > 0.14))
                    {
                        _isCoasting = true;
                        _inertiaTimer.Start();
                    }
                    else
                    {
                        _velMmX = 0;
                        _velMmY = 0;
                    }
                }
                else if (fingers.Count == 1 && _isCoasting)
                {
                    StopCoasting();
                }
                _isTracking2 = false;
                _isTracking3 = false;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
    private static void SendWheel(int delta, bool horizontal)
    {
        var input = new INPUT
        {
            type = 0,
            mi = new MOUSEINPUT
            {
                dwFlags = horizontal ? 0x01000u : 0x0800u,
                mouseData = unchecked((uint)delta)
            }
        };
        SendInput(1, new INPUT[] { input }, Marshal.SizeOf(typeof(INPUT)));
    }
    public void Dispose()
    {
        _inertiaTimer.Stop();
        _inertiaTimer.Dispose();
        _tcpServer?.Stop();
        _macStream?.Dispose();
        _connectedMac?.Dispose();
        DestroyHandle();
    }
    #region Win32 P/Invoke
    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTDEVICE { public ushort usUsagePage, usUsage; public uint dwFlags; public IntPtr hwndTarget; }
    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTHEADER { public uint dwType, dwSize; public IntPtr hDevice, wParam; }
    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public MOUSEINPUT mi; }
    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    struct CURSORINFO { public int cbSize; public int flags; public IntPtr hCursor; public Point ptScreenPos; }
    [DllImport("user32.dll")]
    static extern bool GetCursorInfo(out CURSORINFO pci);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);
    [DllImport("user32.dll")]
    static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);
    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    #endregion
}