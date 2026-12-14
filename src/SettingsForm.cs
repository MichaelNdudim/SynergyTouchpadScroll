using System;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;

namespace SynergyTouchpadScroll;

public class AppSettings
{
    public bool Enabled { get; set; } = true;
    public bool UseMacCompanion { get; set; } = true;
    // Blank = accept the companion from any address. Set it to your Mac's IP
    // to refuse connections from anything else on the network.
    public string MacIpAddress { get; set; } = "";
    public int TcpPort { get; set; } = 54321;
    // With the Mac companion on: scroll through Synergy (same speed and feel as
    // companion off) and use TCP only for gestures. Off = 1:1 pixel scrolling.
    public bool ScrollThroughSynergy { get; set; } = true;

    public bool InvertVertical { get; set; } = false;
    public bool InvertHorizontal { get; set; } = false;
    public int ScrollSpeed { get; set; } = 55;          // Calibrated to 47.6 counts/mm
    public bool AccelerationEnabled { get; set; } = true; // Gentle slow precision, faster flicks
    public int Smoothness { get; set; } = 45;
    public bool InertiaEnabled { get; set; } = true;
    public int InertiaStrength { get; set; } = 70;

    public bool EnableThreeFingerSwipes { get; set; } = true;
    public bool EnablePinchZoom { get; set; } = true;
    public bool StartMinimized { get; set; } = false;
    public bool AlwaysActiveOverride { get; set; } = false;

    // Settings live in %APPDATA%\SynergyTouchpadScroll so they survive moving
    // or updating the .exe, and work even if the .exe is in a read-only
    // folder such as Program Files.
    private static string SettingsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SynergyTouchpadScroll");

    private static string SettingsPath => Path.Combine(SettingsDir, "settings.json");

    // Where older versions kept settings: next to the .exe.
    private static string LegacySettingsPath => Path.Combine(AppContext.BaseDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);

            // One-time move of settings from older versions.
            if (!File.Exists(SettingsPath) && File.Exists(LegacySettingsPath))
                File.Copy(LegacySettingsPath, SettingsPath);

            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch
        {
            // A damaged file shouldn't stop the app: keep a copy for
            // troubleshooting and start over with defaults.
            try { File.Copy(SettingsPath, SettingsPath + ".bad", overwrite: true); } catch { }
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });

            // Write to a temp file, then swap it in, so a crash or power loss
            // mid-save can't leave a half-written settings file.
            string tmp = SettingsPath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, SettingsPath, overwrite: true);
        }
        catch { }
    }
}

public class SettingsForm : Form
{
    private readonly TouchpadBridge _bridge;
    private readonly Label _statusLabel;
    private readonly Label _debugLabel;
    private readonly System.Windows.Forms.Timer _statusTimer;

    public SettingsForm(AppSettings s, TouchpadBridge bridge)
    {
        _bridge = bridge;

        Text = "Synergy Magic Trackpad Bridge";
        Size = new Size(490, 740);
        Icon = AppIcon.Get();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 2,
            RowCount = 18
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));

        _statusLabel = new Label
        {
            Text = "Status: Checking...",
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = Color.DarkBlue,
            Padding = new Padding(0, 0, 0, 8)
        };
        layout.Controls.Add(_statusLabel, 0, 0);
        layout.SetColumnSpan(_statusLabel, 2);

        var chkEnabled = new CheckBox { Text = "Enable Touchpad Bridge", Checked = s.Enabled, AutoSize = true };
        chkEnabled.CheckedChanged += (_, _) => { s.Enabled = chkEnabled.Checked; s.Save(); };
        layout.Controls.Add(chkEnabled, 0, 1);
        layout.SetColumnSpan(chkEnabled, 2);

        var chkCompanion = new CheckBox { Text = "Use Mac TCP Pixel Companion (1:1 Smooth + Gestures)", Checked = s.UseMacCompanion, AutoSize = true };
        layout.Controls.Add(chkCompanion, 0, 2);
        layout.SetColumnSpan(chkCompanion, 2);

        var chkSynergyScroll = new CheckBox { Text = "Scroll through Synergy (same feel as TCP off; untick for 1:1 pixel)", Checked = s.ScrollThroughSynergy, AutoSize = true, Enabled = s.UseMacCompanion };
        layout.Controls.Add(chkSynergyScroll, 0, 3);
        layout.SetColumnSpan(chkSynergyScroll, 2);

        var lblPort = new Label { Text = "TCP Bridge Port (restart to apply):", AutoSize = true, Anchor = AnchorStyles.Left, Enabled = s.UseMacCompanion };
        var numPort = new NumericUpDown { Minimum = 1024, Maximum = 65535, Value = Math.Clamp(s.TcpPort, 1024, 65535), Dock = DockStyle.Left, Width = 100, Enabled = s.UseMacCompanion };
        numPort.ValueChanged += (_, _) => { s.TcpPort = (int)numPort.Value; s.Save(); };
        chkCompanion.CheckedChanged += (_, _) =>
        {
            s.UseMacCompanion = chkCompanion.Checked;
            lblPort.Enabled = s.UseMacCompanion;
            numPort.Enabled = s.UseMacCompanion;
            chkSynergyScroll.Enabled = s.UseMacCompanion;
            s.Save();
        };
        layout.Controls.Add(lblPort, 0, 4);
        layout.Controls.Add(numPort, 1, 4);

        var chkInvV = new CheckBox { Text = "Invert Vertical Scroll (Natural Scrolling)", Checked = s.InvertVertical, AutoSize = true };
        chkInvV.CheckedChanged += (_, _) => { s.InvertVertical = chkInvV.Checked; s.Save(); };
        layout.Controls.Add(chkInvV, 0, 5);
        layout.SetColumnSpan(chkInvV, 2);

        var chkInvH = new CheckBox { Text = "Invert Horizontal Scroll", Checked = s.InvertHorizontal, AutoSize = true };
        chkInvH.CheckedChanged += (_, _) => { s.InvertHorizontal = chkInvH.Checked; s.Save(); };
        layout.Controls.Add(chkInvH, 0, 6);
        layout.SetColumnSpan(chkInvH, 2);

        var lblSpeed = new Label { Text = $"Scroll Sensitivity: {s.ScrollSpeed}%", AutoSize = true, Anchor = AnchorStyles.Left };
        var trkSpeed = new TrackBar { Minimum = 10, Maximum = 100, Value = Math.Clamp(s.ScrollSpeed, 10, 100), TickFrequency = 10, Dock = DockStyle.Fill };
        trkSpeed.ValueChanged += (_, _) =>
        {
            s.ScrollSpeed = trkSpeed.Value;
            lblSpeed.Text = $"Scroll Sensitivity: {s.ScrollSpeed}%";
            s.Save();
        };
        layout.Controls.Add(lblSpeed, 0, 7);
        layout.Controls.Add(trkSpeed, 1, 7);

        var chkAccel = new CheckBox { Text = "Enable Dynamic Scroll Acceleration (Fine slow, fast flick)", Checked = s.AccelerationEnabled, AutoSize = true };
        chkAccel.CheckedChanged += (_, _) => { s.AccelerationEnabled = chkAccel.Checked; s.Save(); };
        // Acceleration only applies to 1:1 pixel scrolling.
        void UpdateAccelEnabled() => chkAccel.Enabled = s.UseMacCompanion && !s.ScrollThroughSynergy;
        UpdateAccelEnabled();
        chkCompanion.CheckedChanged += (_, _) => UpdateAccelEnabled();
        chkSynergyScroll.CheckedChanged += (_, _) => { s.ScrollThroughSynergy = chkSynergyScroll.Checked; s.Save(); UpdateAccelEnabled(); };
        layout.Controls.Add(chkAccel, 0, 8);
        layout.SetColumnSpan(chkAccel, 2);

        var chkInertia = new CheckBox { Text = "Enable Momentum / Coasting After Release", Checked = s.InertiaEnabled, AutoSize = true };
        layout.Controls.Add(chkInertia, 0, 9);
        layout.SetColumnSpan(chkInertia, 2);

        var lblInertia = new Label { Text = $"Coasting Length: {s.InertiaStrength}%", AutoSize = true, Anchor = AnchorStyles.Left, Enabled = s.InertiaEnabled };
        var trkInertia = new TrackBar { Minimum = 10, Maximum = 100, Value = Math.Clamp(s.InertiaStrength, 10, 100), TickFrequency = 10, Dock = DockStyle.Fill, Enabled = s.InertiaEnabled };
        trkInertia.ValueChanged += (_, _) =>
        {
            s.InertiaStrength = trkInertia.Value;
            lblInertia.Text = $"Coasting Length: {s.InertiaStrength}%";
            s.Save();
        };
        chkInertia.CheckedChanged += (_, _) =>
        {
            s.InertiaEnabled = chkInertia.Checked;
            lblInertia.Enabled = s.InertiaEnabled;
            trkInertia.Enabled = s.InertiaEnabled;
            s.Save();
        };
        layout.Controls.Add(lblInertia, 0, 10);
        layout.Controls.Add(trkInertia, 1, 10);

        var chk3Finger = new CheckBox { Text = "3-Finger Swipes (Spaces / Mission Control / Exposé)", Checked = s.EnableThreeFingerSwipes, AutoSize = true };
        chk3Finger.CheckedChanged += (_, _) => { s.EnableThreeFingerSwipes = chk3Finger.Checked; s.Save(); };
        layout.Controls.Add(chk3Finger, 0, 11);
        layout.SetColumnSpan(chk3Finger, 2);

        var chkPinch = new CheckBox { Text = "2-Finger Pinch-to-Zoom (Cmd + / Cmd -)", Checked = s.EnablePinchZoom, AutoSize = true };
        chkPinch.CheckedChanged += (_, _) => { s.EnablePinchZoom = chkPinch.Checked; s.Save(); };
        layout.Controls.Add(chkPinch, 0, 12);
        layout.SetColumnSpan(chkPinch, 2);

        var chkMinimized = new CheckBox { Text = "Start Minimized in System Tray on Launch", Checked = s.StartMinimized, AutoSize = true };
        chkMinimized.CheckedChanged += (_, _) => { s.StartMinimized = chkMinimized.Checked; s.Save(); };
        layout.Controls.Add(chkMinimized, 0, 13);
        layout.SetColumnSpan(chkMinimized, 2);

        // Start with Windows: stored in the registry (HKCU\...\Run), not in
        // settings.json, so this checkbox always shows the real state.
        var chkStartup = new CheckBox { Text = "Start with Windows (launches minimized to the tray)", Checked = StartupManager.IsEnabled(), AutoSize = true };
        chkStartup.CheckedChanged += (_, _) =>
        {
            if (!StartupManager.SetEnabled(chkStartup.Checked))
            {
                MessageBox.Show("Couldn't change the Windows startup setting.", "Start with Windows",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                chkStartup.Checked = StartupManager.IsEnabled();
            }
        };
        layout.Controls.Add(chkStartup, 0, 14);
        layout.SetColumnSpan(chkStartup, 2);

        var lblMacIp = new Label { Text = "Only allow Mac at IP (blank = any):", AutoSize = true, Anchor = AnchorStyles.Left, Enabled = s.UseMacCompanion };
        var txtMacIp = new TextBox { Text = s.MacIpAddress, Dock = DockStyle.Left, Width = 140, PlaceholderText = "e.g. 192.168.1.50", Enabled = s.UseMacCompanion };
        txtMacIp.Leave += (_, _) =>
        {
            string ip = txtMacIp.Text.Trim();
            if (ip.Length > 0 && !System.Net.IPAddress.TryParse(ip, out _))
            {
                MessageBox.Show($"\"{ip}\" isn't a valid IP address.", "Mac IP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtMacIp.Text = s.MacIpAddress;
                return;
            }
            s.MacIpAddress = ip;
            s.Save();
        };
        chkCompanion.CheckedChanged += (_, _) =>
        {
            lblMacIp.Enabled = chkCompanion.Checked;
            txtMacIp.Enabled = chkCompanion.Checked;
        };
        layout.Controls.Add(lblMacIp, 0, 15);
        layout.Controls.Add(txtMacIp, 1, 15);

        _debugLabel = new Label
        {
            Text = "Link: Starting...",
            AutoSize = true,
            ForeColor = Color.DarkSlateGray,
            Padding = new Padding(0, 4, 0, 6)
        };
        layout.Controls.Add(_debugLabel, 0, 16);
        layout.SetColumnSpan(_debugLabel, 2);

        var btnTest = new Button { Text = "Test Mac Connection", AutoSize = true, Anchor = AnchorStyles.Left };
        btnTest.Click += (_, _) => _bridge.SendTestPacket();
        layout.Controls.Add(btnTest, 0, 17);

        var btnHide = new Button { Text = "Hide to System Tray", AutoSize = true, Anchor = AnchorStyles.Right };
        btnHide.Click += (_, _) => Hide();
        layout.Controls.Add(btnHide, 1, 17);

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
            _debugLabel.Text = $"Link: {_bridge.LastLinkInfo}";
        };
        _statusTimer.Start();
    }
}
