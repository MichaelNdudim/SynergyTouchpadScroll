using System;
using System.Drawing;
using System.IO;
using Microsoft.Win32;

namespace SynergyTouchpadScroll;

/// <summary>
/// "Start with Windows" via the current user's Run key. No admin rights
/// needed, and it shows up in Task Manager's Startup tab, where users can
/// turn it off themselves.
/// </summary>
public static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SynergyMagicTrackpadBridge";

    private static string? ExePath => Environment.ProcessPath;

    private static string CommandLine => $"\"{ExePath}\" --minimized";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(ValueName) is string;
        }
        catch { return false; }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (enabled)
            {
                if (string.IsNullOrEmpty(ExePath)) return false;
                key.SetValue(ValueName, CommandLine);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch { return false; }
    }

    /// <summary>If startup is on but the .exe was moved, update the saved path.</summary>
    public static void RefreshPathIfEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key?.GetValue(ValueName) is string current && !string.IsNullOrEmpty(ExePath)
                && !string.Equals(current, CommandLine, StringComparison.OrdinalIgnoreCase))
            {
                key.SetValue(ValueName, CommandLine);
            }
        }
        catch { }
    }
}

/// <summary>Loads the app icon embedded in the .exe, with a safe fallback.</summary>
public static class AppIcon
{
    private static Icon? _cached;

    public static Icon Get()
    {
        if (_cached != null) return _cached;
        try
        {
            using Stream? s = typeof(AppIcon).Assembly.GetManifestResourceStream("SynergyTouchpadScroll.app.ico");
            if (s != null) return _cached = new Icon(s);
        }
        catch { }
        return _cached = SystemIcons.Application;
    }
}
