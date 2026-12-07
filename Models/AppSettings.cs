namespace AccessoriesStat.Models;

public enum TrayIconStyle
{
    Numeric,
    BatteryBar
}

public enum AppTheme
{
    System,
    Dark,
    Light
}

public class DevicePreference
{
    public string? CustomName { get; set; }
    public string? LastKnownName { get; set; }
    public bool IsPinned { get; set; }
    public int? LastKnownBatteryLevel { get; set; }
}

public class AppSettings
{
    public bool NotificationsEnabled { get; set; } = true;
    public int LowBatteryThreshold { get; set; } = 20;
    public TrayIconStyle TrayIconStyle { get; set; } = TrayIconStyle.Numeric;
    public AppTheme Theme { get; set; } = AppTheme.System;
    public bool ShowDisconnectedDevices { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public int RefreshIntervalSeconds { get; set; } = 60;
    public Dictionary<string, DevicePreference> Devices { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
