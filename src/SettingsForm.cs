using System;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;

namespace SynergyTouchpadScroll;

public class AppSettings
{
    public bool Enabled { get; set; } = true;
    public bool InvertVertical { get; set; } = false;
    public bool InvertHorizontal { get; set; } = false;
    public int ScrollSpeed { get; set; } = 55;
    public int Smoothness { get; set; } = 60;
    public bool AlwaysActiveOverride { get; set; } = false;

    // Stored in %APPDATA% so settings persist even when the .exe lives in a
    // read-only folder such as Program Files.
    private static string SettingsPath
    {
        get
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SynergyTouchpadScroll");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "settings.json");
        }
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch { }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
        }
        catch { }
    }
}

public class SettingsForm : Form
{
    private readonly TouchpadBridge _bridge;
    private readonly Label _statusLabel;
    private readonly System.Windows.Forms.Timer _statusTimer;

    public SettingsForm(AppSettings s, TouchpadBridge bridge)
    {
        _bridge = bridge;

        Text = "Synergy Magic Trackpad Scroll Bridge";
        Size = new Size(420, 390);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 2,
            RowCount = 8
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));

        _statusLabel = new Label
        {
            Text = "Status: Checking...",
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = Color.DarkBlue,
            Padding = new Padding(0, 0, 0, 10)
        };
        layout.Controls.Add(_statusLabel, 0, 0);
        layout.SetColumnSpan(_statusLabel, 2);

        var chkEnabled = new CheckBox { Text = "Enable Touchpad Scroll Bridge", Checked = s.Enabled, AutoSize = true };
        chkEnabled.CheckedChanged += (_, _) => { s.Enabled = chkEnabled.Checked; s.Save(); };
        layout.Controls.Add(chkEnabled, 0, 1);
        layout.SetColumnSpan(chkEnabled, 2);

        var chkInvV = new CheckBox { Text = "Invert Vertical Scroll (Natural Scrolling)", Checked = s.InvertVertical, AutoSize = true };
        chkInvV.CheckedChanged += (_, _) => { s.InvertVertical = chkInvV.Checked; s.Save(); };
        layout.Controls.Add(chkInvV, 0, 2);
        layout.SetColumnSpan(chkInvV, 2);

        var chkInvH = new CheckBox { Text = "Invert Horizontal Scroll", Checked = s.InvertHorizontal, AutoSize = true };
        chkInvH.CheckedChanged += (_, _) => { s.InvertHorizontal = chkInvH.Checked; s.Save(); };
        layout.Controls.Add(chkInvH, 0, 3);
        layout.SetColumnSpan(chkInvH, 2);

        var lblSpeed = new Label { Text = $"Scroll Speed: {s.ScrollSpeed}%", AutoSize = true, Anchor = AnchorStyles.Left };
        var trkSpeed = new TrackBar { Minimum = 10, Maximum = 100, Value = Math.Clamp(s.ScrollSpeed, 10, 100), TickFrequency = 10, Dock = DockStyle.Fill };
        trkSpeed.ValueChanged += (_, _) =>
        {
            s.ScrollSpeed = trkSpeed.Value;
            lblSpeed.Text = $"Scroll Speed: {s.ScrollSpeed}%";
            s.Save();
        };
        layout.Controls.Add(lblSpeed, 0, 4);
        layout.Controls.Add(trkSpeed, 1, 4);

        var lblSmooth = new Label { Text = $"Smoothness: {GetSmoothLabel(s.Smoothness)}", AutoSize = true, Anchor = AnchorStyles.Left };
        var trkSmooth = new TrackBar { Minimum = 20, Maximum = 120, Value = 140 - Math.Clamp(s.Smoothness, 20, 120), TickFrequency = 20, Dock = DockStyle.Fill };
        trkSmooth.ValueChanged += (_, _) =>
        {
            s.Smoothness = 140 - trkSmooth.Value;
            lblSmooth.Text = $"Smoothness: {GetSmoothLabel(s.Smoothness)}";
            s.Save();
        };
        layout.Controls.Add(lblSmooth, 0, 5);
        layout.Controls.Add(trkSmooth, 1, 5);

        var chkOverride = new CheckBox { Text = "Force Active on Windows too (Disable Auto-Pause)", Checked = s.AlwaysActiveOverride, AutoSize = true };
        chkOverride.CheckedChanged += (_, _) => { s.AlwaysActiveOverride = chkOverride.Checked; s.Save(); };
        layout.Controls.Add(chkOverride, 0, 6);
        layout.SetColumnSpan(chkOverride, 2);

        var btnHide = new Button { Text = "Hide to System Tray", AutoSize = true, Anchor = AnchorStyles.Right };
        btnHide.Click += (_, _) => Hide();
        layout.Controls.Add(btnHide, 1, 7);

        Controls.Add(layout);

        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
        };

        _statusTimer = new System.Windows.Forms.Timer { Interval = 250 };
        _statusTimer.Tick += (_, _) =>
        {
            _statusLabel.Text = $"Status: {_bridge.CurrentStatus}";
            _statusLabel.ForeColor = _bridge.IsActiveOnRemote ? Color.DarkGreen : Color.DimGray;
        };
        _statusTimer.Start();
    }

    private static string GetSmoothLabel(int tickSize) => tickSize switch
    {
        <= 35 => "Ultra Smooth",
        <= 75 => "Balanced",
        _ => "Standard Clicks"
    };
}
