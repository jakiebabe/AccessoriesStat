using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AccessoriesStat.Models;

public enum DeviceCategory
{
    Keyboard,
    Mouse,
    Headset,
    Audio,
    Gamepad,
    Other
}

public class BluetoothDeviceInfo : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string? _customName;
    private DeviceCategory _category = DeviceCategory.Other;
    private int? _batteryLevel;
    private int? _lastKnownBatteryLevel;
    private bool _isConnected;
    private bool _isPinned;
    private DateTime _lastUpdated = DateTime.Now;
    private string _protocol = "Bluetooth";

    /// <summary>Stable identifier (ContainerId or normalized device ID).</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Raw AEP / Bluetooth device ID used for WinRT APIs.</summary>
    public string RawDeviceId { get; set; } = string.Empty;

    /// <summary>6-byte Bluetooth MAC address packed into a 64-bit integer.</summary>
    public ulong BluetoothAddress { get; set; }

    public string Name
    {
        get => _name;
        set
        {
            if (SetField(ref _name, value))
                OnPropertyChanged(nameof(DisplayName));
        }
    }

    public string? CustomName
    {
        get => _customName;
        set
        {
            if (SetField(ref _customName, value))
                OnPropertyChanged(nameof(DisplayName));
        }
    }

    public string DisplayName => string.IsNullOrWhiteSpace(CustomName) ? Name : CustomName!;

    public DeviceCategory Category
    {
        get => _category;
        set
        {
            if (SetField(ref _category, value))
                OnPropertyChanged(nameof(CategoryGlyph));
        }
    }

    /// <summary>Segoe Fluent Icons / Segoe MDL2 Assets glyph for the device category.</summary>
    public string CategoryGlyph => Category switch
    {
        DeviceCategory.Keyboard => "\uE765", // KeyboardClassic
        DeviceCategory.Mouse => "\uE962",    // Mouse
        DeviceCategory.Headset => "\uE95B",  // Headset
        DeviceCategory.Audio => "\uE7F6",    // Headphone
        DeviceCategory.Gamepad => "\uE7FC",  // Game
        _ => "\uE702"                        // Bluetooth
    };

    public int? BatteryLevel
    {
        get => _batteryLevel;
        set
        {
            if (SetField(ref _batteryLevel, value))
            {
                if (value.HasValue)
                    LastKnownBatteryLevel = value.Value;
                OnPropertyChanged(nameof(EffectiveBatteryLevel));
                OnPropertyChanged(nameof(BatteryText));
                OnPropertyChanged(nameof(HasBattery));
            }
        }
    }

    public int? LastKnownBatteryLevel
    {
        get => _lastKnownBatteryLevel;
        set
        {
            if (SetField(ref _lastKnownBatteryLevel, value))
            {
                OnPropertyChanged(nameof(EffectiveBatteryLevel));
                OnPropertyChanged(nameof(BatteryText));
                OnPropertyChanged(nameof(HasBattery));
            }
        }
    }

    public int? EffectiveBatteryLevel => IsConnected ? (BatteryLevel ?? LastKnownBatteryLevel) : LastKnownBatteryLevel;

    public bool HasBattery => EffectiveBatteryLevel.HasValue;

    public string BatteryText => EffectiveBatteryLevel.HasValue ? $"{EffectiveBatteryLevel.Value}%" : "N/A";

    public bool IsConnected
    {
        get => _isConnected;
        set
        {
            if (SetField(ref _isConnected, value))
            {
                OnPropertyChanged(nameof(EffectiveBatteryLevel));
                OnPropertyChanged(nameof(BatteryText));
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    public string StatusText => IsConnected ? $"{Protocol} · Connected" : "Disconnected";

    public bool IsPinned
    {
        get => _isPinned;
        set => SetField(ref _isPinned, value);
    }

    public DateTime LastUpdated
    {
        get => _lastUpdated;
        set => SetField(ref _lastUpdated, value);
    }

    public string Protocol
    {
        get => _protocol;
        set
        {
            if (SetField(ref _protocol, value))
                OnPropertyChanged(nameof(StatusText));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
