using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SynergyTouchpadScroll;

static class Program
{
    [STAThread]
    static void Main()
    {
        // Only one copy may run; two copies would send every scroll twice.
        using var mutex = new System.Threading.Mutex(true, "SynergyTouchpadScroll_SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            MessageBox.Show("Synergy Touchpad Scroll Bridge is already running. Look for it in the system tray.",
                "Already running", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayAppContext());
    }
}

public class TrayAppContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly TouchpadBridge _bridge;
    private readonly SettingsForm _settingsForm;

    public TrayAppContext()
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
            Icon = SystemIcons.Application,
            Text = "Synergy Touchpad Scroll Bridge",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ShowSettings();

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

    private readonly AppSettings _settings;
    private bool _isTracking = false;
    private double _lastMidX = 0;
    private double _lastMidY = 0;
    private double _accumX = 0;
    private double _accumY = 0;

    public string CurrentStatus { get; private set; } = "Paused (Cursor on Windows)";
    public bool IsActiveOnRemote { get; private set; } = false;

    public TouchpadBridge(AppSettings settings)
    {
        _settings = settings;
        CreateHandle(new CreateParams());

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

    private void ProcessRawInput(IntPtr hRawInput)
    {
        if (!_settings.Enabled)
        {
            CurrentStatus = "Disabled";
            IsActiveOnRemote = false;
            return;
        }

        bool onMac = CheckIsOnMacBook();
        IsActiveOnRemote = onMac;
        CurrentStatus = onMac ? "ACTIVE (Controlling MacBook)" : "Paused (Cursor on Windows)";

        if (!onMac)
        {
            _isTracking = false;
            _accumX = 0;
            _accumY = 0;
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

            double sumX = 0, sumY = 0;
            int activeFingers = 0;

            for (int slot = 0; slot < 5; slot++)
            {
                int offset = 2 + (slot * 9);
                ushort sx = BitConverter.ToUInt16(report, offset + 1);
                ushort sy = BitConverter.ToUInt16(report, offset + 3);

                if (sx != 0 || sy != 0)
                {
                    sumX += sx;
                    sumY += sy;
                    activeFingers++;
                }
            }

            if (activeFingers == 2)
            {
                double midX = sumX / 2.0;
                double midY = sumY / 2.0;

                if (!_isTracking)
                {
                    _isTracking = true;
                    _lastMidX = midX;
                    _lastMidY = midY;
                    _accumX = 0;
                    _accumY = 0;
                    return;
                }

                double dx = midX - _lastMidX;
                double dy = midY - _lastMidY;
                _lastMidX = midX;
                _lastMidY = midY;

                if (Math.Abs(dx) > 1000 || Math.Abs(dy) > 1000) return;

                double pixelsPer120 = 520.0 - (_settings.ScrollSpeed * 4.4);
                int tickSize = _settings.Smoothness;
                double threshold = pixelsPer120 * (tickSize / 120.0);

                int dirV = _settings.InvertVertical ? -1 : 1;
                int dirH = _settings.InvertHorizontal ? 1 : -1;

                _accumY += dy * dirV;
                _accumX += dx * dirH;

                while (Math.Abs(_accumY) >= threshold)
                {
                    int step = _accumY > 0 ? tickSize : -tickSize;
                    SendWheel(step, horizontal: false);
                    _accumY -= (_accumY > 0 ? threshold : -threshold);
                }

                while (Math.Abs(_accumX) >= threshold)
                {
                    int step = _accumX > 0 ? tickSize : -tickSize;
                    SendWheel(step, horizontal: true);
                    _accumX -= (_accumX > 0 ? threshold : -threshold);
                }
            }
            else
            {
                _isTracking = false;
                _accumX = 0;
                _accumY = 0;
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

    public void Dispose() => DestroyHandle();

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
