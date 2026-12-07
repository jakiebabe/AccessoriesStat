using AccessoriesStat.Models;

namespace AccessoriesStat.Services;

public class NotificationService
{
    private readonly SettingsService _settingsService;
    private readonly TrayIconManager _trayIconManager;
    private readonly HashSet<string> _notifiedDeviceIds = new(StringComparer.OrdinalIgnoreCase);

    public NotificationService(SettingsService settingsService, TrayIconManager trayIconManager)
    {
        _settingsService = settingsService;
        _trayIconManager = trayIconManager;
    }

    public void CheckDevices(IReadOnlyList<BluetoothDeviceInfo> devices)
    {
        var settings = _settingsService.Settings;
        if (!settings.NotificationsEnabled)
            return;

        var threshold = settings.LowBatteryThreshold;

        foreach (var device in devices)
        {
            if (!device.IsConnected || !device.BatteryLevel.HasValue)
                continue;

            var level = device.BatteryLevel.Value;

            if (level <= threshold)
            {
                if (_notifiedDeviceIds.Add(device.Id))
                {
                    _trayIconManager.ShowLowBatteryNotification(device);
                }
            }
            else if (level >= threshold + 5)
            {
                // Device was recharged; allow future notifications
                _notifiedDeviceIds.Remove(device.Id);
            }
        }
    }
}
