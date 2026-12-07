using System.Drawing;
using System.Windows.Forms;
using AccessoriesStat.Models;

namespace AccessoriesStat.Services;

public class TrayIconManager : IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly NotifyIcon _mainIcon;
    private readonly Dictionary<string, NotifyIcon> _pinnedIcons = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public event EventHandler? ToggleFlyoutRequested;
    public event EventHandler? RefreshRequested;
    public event EventHandler? OpenSettingsRequested;
    public event EventHandler? ExitRequested;

    public TrayIconManager(SettingsService settingsService)
    {
        _settingsService = settingsService;
        _mainIcon = CreateNotifyIcon("AccessoriesStat");
        _mainIcon.Icon = TrayIconRenderer.CreateMainIcon(null, _settingsService.Settings.LowBatteryThreshold);
        _mainIcon.Visible = true;
    }

    public void UpdateDevices(IReadOnlyList<BluetoothDeviceInfo> devices)
    {
        if (_disposed) return;

        var settings = _settingsService.Settings;
        var connected = devices.Where(d => d.IsConnected).ToList();

        // Update main icon & tooltip
        var lowestBattery = connected
            .Where(d => d.EffectiveBatteryLevel.HasValue)
            .Select(d => d.EffectiveBatteryLevel!.Value)
            .DefaultIfEmpty(-1)
            .Min();

        ReplaceIcon(_mainIcon, TrayIconRenderer.CreateMainIcon(
            lowestBattery >= 0 ? lowestBattery : null,
            settings.LowBatteryThreshold));

        _mainIcon.Text = BuildMainTooltip(connected);

        // Determine which devices should have pinned tray icons
        var pinnedDevices = devices
            .Where(d => d.IsPinned && (d.IsConnected || settings.ShowDisconnectedDevices))
            .ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);

        // Remove icons no longer pinned
        var toRemove = _pinnedIcons.Keys.Where(id => !pinnedDevices.ContainsKey(id)).ToList();
        foreach (var id in toRemove)
        {
            var icon = _pinnedIcons[id];
            icon.Visible = false;
            icon.Icon?.Dispose();
            icon.Dispose();
            _pinnedIcons.Remove(id);
        }

        // Create or update pinned icons
        foreach (var (id, device) in pinnedDevices)
        {
            if (!_pinnedIcons.TryGetValue(id, out var ni))
            {
                ni = CreateNotifyIcon(device.DisplayName);
                _pinnedIcons[id] = ni;
            }

            var rendered = TrayIconRenderer.CreateDeviceIcon(device, settings.TrayIconStyle, settings.LowBatteryThreshold);
            ReplaceIcon(ni, rendered);

            var status = device.IsConnected ? device.BatteryText : $"Disconnected (Last: {device.BatteryText})";
            ni.Text = TruncateTooltip($"{device.DisplayName}: {status}");
            ni.Visible = true;
        }
    }

    public void ShowLowBatteryNotification(BluetoothDeviceInfo device)
    {
        if (_disposed || !device.EffectiveBatteryLevel.HasValue) return;

        var title = $"Low Battery: {device.DisplayName}";
        var body = $"{device.DisplayName} is at {device.EffectiveBatteryLevel.Value}% battery.";
        _mainIcon.ShowBalloonTip(5000, title, body, ToolTipIcon.Warning);
    }

    public void ShowTestNotification(int threshold)
    {
        if (_disposed) return;

        _mainIcon.Visible = true;
        var title = "AccessoriesStat — Test Notification";
        var body = $"Low-battery alerts are active (threshold: {threshold}%).";
        _mainIcon.ShowBalloonTip(5000, title, body, ToolTipIcon.Warning);
    }

    private NotifyIcon CreateNotifyIcon(string initialText)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open AccessoriesStat", null, (_, _) => ToggleFlyoutRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add("Refresh Now", null, (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add("Settings...", null, (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        var ni = new NotifyIcon
        {
            Text = TruncateTooltip(initialText),
            ContextMenuStrip = menu
        };

        ni.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ToggleFlyoutRequested?.Invoke(this, EventArgs.Empty);
        };

        return ni;
    }

    private static void ReplaceIcon(NotifyIcon ni, Icon newIcon)
    {
        var old = ni.Icon;
        ni.Icon = newIcon;
        old?.Dispose();
    }

    private static string BuildMainTooltip(List<BluetoothDeviceInfo> connected)
    {
        if (connected.Count == 0)
            return "AccessoriesStat — No Bluetooth devices connected";

        var lines = connected
            .Take(3)
            .Select(d => $"{d.DisplayName}: {d.BatteryText}");

        var text = string.Join("\n", lines);
        if (connected.Count > 3)
            text += $"\n+{connected.Count - 3} more";

        return TruncateTooltip(text);
    }

    private static string TruncateTooltip(string text)
    {
        // NotifyIcon.Text max length in .NET WinForms is 127 chars (63 on older builds; keep <= 63 for universal safety)
        const int maxLen = 63;
        return text.Length <= maxLen ? text : text[..(maxLen - 1)] + "…";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        foreach (var icon in _pinnedIcons.Values)
        {
            icon.Visible = false;
            icon.Icon?.Dispose();
            icon.Dispose();
        }
        _pinnedIcons.Clear();

        _mainIcon.Visible = false;
        _mainIcon.Icon?.Dispose();
        _mainIcon.Dispose();
    }
}
