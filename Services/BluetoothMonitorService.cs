using System.Runtime.InteropServices;
using AccessoriesStat.Models;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace AccessoriesStat.Services;

public class BluetoothMonitorService : IDisposable
{
    // DEVPKEY_Device_BatteryLevel (Windows PnP Bluetooth battery property)
    private const string BatteryLevelProperty = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private const string ContainerIdProperty = "System.Devices.ContainerId";
    private const string AepContainerIdProperty = "System.Devices.Aep.ContainerId";
    private const string AepIsConnectedProperty = "System.Devices.Aep.IsConnected";
    private const string AepCategoryProperty = "System.Devices.Aep.Category";
    private const string AepDeviceAddressProperty = "System.Devices.Aep.DeviceAddress";

    private readonly SettingsService _settingsService;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private System.Threading.Timer? _pollTimer;
    private bool _disposed;

    public IReadOnlyList<BluetoothDeviceInfo> Devices { get; private set; } = Array.Empty<BluetoothDeviceInfo>();

    public event EventHandler<IReadOnlyList<BluetoothDeviceInfo>>? DevicesUpdated;

    public BluetoothMonitorService(SettingsService settingsService)
    {
        _settingsService = settingsService;
        _settingsService.SettingsChanged += (_, _) => UpdatePollingInterval();
    }

    public void Start()
    {
        UpdatePollingInterval();
        _ = RefreshAsync();
    }

    private void UpdatePollingInterval()
    {
        if (_disposed) return;

        var intervalSec = Math.Clamp(_settingsService.Settings.RefreshIntervalSeconds, 15, 600);
        var period = TimeSpan.FromSeconds(intervalSec);

        if (_pollTimer is null)
        {
            _pollTimer = new System.Threading.Timer(
                _ => _ = RefreshAsync(),
                null,
                period,
                period);
        }
        else
        {
            _pollTimer.Change(period, period);
        }
    }

    public async Task RefreshAsync()
    {
        if (_disposed) return;
        if (!await _refreshLock.WaitAsync(0)) return;

        try
        {
            var discovered = await DiscoverDevicesAsync();
            var settingsChanged = false;

            foreach (var device in discovered)
            {
                var pref = _settingsService.GetOrCreateDevicePreference(device.Id, device.Name);
                device.CustomName = pref.CustomName;
                device.IsPinned = pref.IsPinned;

                if (device.BatteryLevel.HasValue)
                {
                    if (pref.LastKnownBatteryLevel != device.BatteryLevel.Value)
                    {
                        pref.LastKnownBatteryLevel = device.BatteryLevel.Value;
                        settingsChanged = true;
                    }
                    device.LastKnownBatteryLevel = device.BatteryLevel.Value;
                }
                else if (pref.LastKnownBatteryLevel.HasValue)
                {
                    device.LastKnownBatteryLevel = pref.LastKnownBatteryLevel.Value;
                }
            }

            if (settingsChanged)
            {
                _settingsService.Save();
            }

            var ordered = discovered
                .OrderByDescending(d => d.IsConnected)
                .ThenBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            Devices = ordered;
            DevicesUpdated?.Invoke(this, ordered);
        }
        catch
        {
            // Keep previous device snapshot on transient Windows API error
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private async Task<List<BluetoothDeviceInfo>> DiscoverDevicesAsync()
    {
        // 1. Read PnP battery levels keyed by ContainerId (works for Classic HFP & BLE)
        var pnpBatteries = await QueryPnpBatteryLevelsAsync();

        // 2. Query paired Bluetooth Classic and Bluetooth LE Association Endpoints
        var additionalProps = new[]
        {
            AepContainerIdProperty,
            AepIsConnectedProperty,
            AepCategoryProperty,
            AepDeviceAddressProperty,
            BatteryLevelProperty
        };

        var merged = new Dictionary<string, BluetoothDeviceInfo>(StringComparer.OrdinalIgnoreCase);

        await CollectFromSelectorAsync(
            BluetoothDevice.GetDeviceSelectorFromPairingState(true),
            "Bluetooth",
            additionalProps,
            pnpBatteries,
            merged);

        await CollectFromSelectorAsync(
            BluetoothLEDevice.GetDeviceSelectorFromPairingState(true),
            "BLE",
            additionalProps,
            pnpBatteries,
            merged);

        // 3. Fallback: for connected BLE devices without PnP battery, try direct GATT Battery Service (0x180F)
        var gattTasks = merged.Values
            .Where(d => d.IsConnected && !d.BatteryLevel.HasValue && d.Protocol.Contains("BLE", StringComparison.OrdinalIgnoreCase))
            .Select(async d =>
            {
                var level = await TryReadGattBatteryLevelAsync(d.RawDeviceId);
                if (level.HasValue)
                {
                    d.BatteryLevel = level.Value;
                }
            });

        await Task.WhenAll(gattTasks);

        return merged.Values.ToList();
    }

    private static async Task<Dictionary<Guid, int>> QueryPnpBatteryLevelsAsync()
    {
        var result = new Dictionary<Guid, int>();

        try
        {
            // Query all PnP device nodes that expose the Bluetooth battery level property
            var devices = await DeviceInformation.FindAllAsync(
                string.Empty,
                new[] { ContainerIdProperty, BatteryLevelProperty },
                DeviceInformationKind.Device);

            foreach (var dev in devices)
            {
                if (!dev.Properties.TryGetValue(BatteryLevelProperty, out var rawBattery) || rawBattery is null)
                    continue;

                if (!dev.Properties.TryGetValue(ContainerIdProperty, out var rawContainer) || rawContainer is not Guid containerId || containerId == Guid.Empty)
                    continue;

                var level = ConvertToBatteryInt(rawBattery);
                if (level.HasValue)
                {
                    // Prefer highest non-zero reading if multiple child nodes exist
                    if (!result.TryGetValue(containerId, out var existing) || (existing == 0 && level.Value > 0))
                    {
                        result[containerId] = level.Value;
                    }
                }
            }
        }
        catch
        {
            // Ignore PnP enumeration errors
        }

        return result;
    }

    private static async Task CollectFromSelectorAsync(
        string selector,
        string protocolLabel,
        string[] additionalProps,
        Dictionary<Guid, int> pnpBatteries,
        Dictionary<string, BluetoothDeviceInfo> merged)
    {
        try
        {
            var endpoints = await DeviceInformation.FindAllAsync(selector, additionalProps);

            foreach (var ep in endpoints)
            {
                if (string.IsNullOrWhiteSpace(ep.Name))
                    continue;

                Guid containerId = Guid.Empty;
                if (ep.Properties.TryGetValue(AepContainerIdProperty, out var cObj) && cObj is Guid g)
                    containerId = g;

                var stableId = containerId != Guid.Empty
                    ? containerId.ToString("D")
                    : ep.Id;

                var isConnected = ep.Properties.TryGetValue(AepIsConnectedProperty, out var connObj) && connObj is bool b && b;

                int? battery = null;
                if (ep.Properties.TryGetValue(BatteryLevelProperty, out var epBatt) && epBatt is not null)
                    battery = ConvertToBatteryInt(epBatt);

                if (!battery.HasValue && containerId != Guid.Empty && pnpBatteries.TryGetValue(containerId, out var pnpBatt))
                    battery = pnpBatt;

                var categories = ep.Properties.TryGetValue(AepCategoryProperty, out var catObj)
                    ? catObj as string[]
                    : null;

                var category = InferCategory(ep.Name, categories);
                var btAddress = ep.Properties.TryGetValue(AepDeviceAddressProperty, out var addrObj)
                    ? ParseBluetoothAddress(addrObj as string)
                    : 0UL;

                if (merged.TryGetValue(stableId, out var existing))
                {
                    existing.IsConnected = existing.IsConnected || isConnected;
                    if (existing.BluetoothAddress == 0 && btAddress != 0)
                        existing.BluetoothAddress = btAddress;
                    if (!existing.BatteryLevel.HasValue && battery.HasValue)
                        existing.BatteryLevel = battery;
                    if (protocolLabel == "BLE")
                    {
                        existing.RawDeviceId = ep.Id;
                        existing.Protocol = existing.Protocol == "Bluetooth" ? "Bluetooth / BLE" : "BLE";
                    }
                    if (existing.Category == DeviceCategory.Other && category != DeviceCategory.Other)
                        existing.Category = category;
                    existing.LastUpdated = DateTime.Now;
                }
                else
                {
                    merged[stableId] = new BluetoothDeviceInfo
                    {
                        Id = stableId,
                        RawDeviceId = ep.Id,
                        BluetoothAddress = btAddress,
                        Name = ep.Name.Trim(),
                        Category = category,
                        BatteryLevel = isConnected ? battery : null,
                        LastKnownBatteryLevel = battery,
                        IsConnected = isConnected,
                        Protocol = protocolLabel,
                        LastUpdated = DateTime.Now
                    };
                }
            }
        }
        catch
        {
            // Ignore selector errors (e.g., Bluetooth radio off or unavailable)
        }
    }

    private static async Task<int?> TryReadGattBatteryLevelAsync(string bleDeviceId)
    {
        try
        {
            using var bleDevice = await BluetoothLEDevice.FromIdAsync(bleDeviceId);
            if (bleDevice is null || bleDevice.ConnectionStatus != BluetoothConnectionStatus.Connected)
                return null;

            var servicesResult = await bleDevice.GetGattServicesForUuidAsync(
                GattServiceUuids.Battery,
                BluetoothCacheMode.Cached);

            if (servicesResult.Status != GattCommunicationStatus.Success || servicesResult.Services.Count == 0)
                return null;

            using var batteryService = servicesResult.Services[0];
            var charsResult = await batteryService.GetCharacteristicsForUuidAsync(
                GattCharacteristicUuids.BatteryLevel,
                BluetoothCacheMode.Cached);

            if (charsResult.Status != GattCommunicationStatus.Success || charsResult.Characteristics.Count == 0)
                return null;

            var readResult = await charsResult.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached);
            if (readResult.Status != GattCommunicationStatus.Success || readResult.Value is null || readResult.Value.Length == 0)
                return null;

            using var reader = DataReader.FromBuffer(readResult.Value);
            var level = reader.ReadByte();
            return Math.Clamp((int)level, 0, 100);
        }
        catch
        {
            return null;
        }
    }

    private static int? ConvertToBatteryInt(object raw)
    {
        try
        {
            var val = Convert.ToInt32(raw);
            return val is >= 0 and <= 100 ? val : null;
        }
        catch
        {
            return null;
        }
    }

    private static DeviceCategory InferCategory(string name, string[]? aepCategories)
    {
        var joinedCats = aepCategories is not null ? string.Join(" ", aepCategories) : string.Empty;
        var combined = $"{name} {joinedCats}".ToLowerInvariant();

        if (combined.Contains("keyboard") || combined.Contains("keychron") || combined.Contains("kbd") || combined.Contains("mx keys") || combined.Contains("magic keyboard"))
            return DeviceCategory.Keyboard;

        if (combined.Contains("mouse") || combined.Contains("trackpad") || combined.Contains("trackball") || combined.Contains("mx master") || combined.Contains("mx anywhere") || combined.Contains("deathadder") || combined.Contains("viper") || combined.Contains("g pro"))
            return DeviceCategory.Mouse;

        if (combined.Contains("headset") || combined.Contains("airpods") || combined.Contains("buds") || combined.Contains("earbud") || combined.Contains("wf-1000") || combined.Contains("wh-1000") || combined.Contains("jabra") || combined.Contains("bose"))
            return DeviceCategory.Headset;

        if (combined.Contains("headphone") || combined.Contains("audio") || combined.Contains("speaker") || combined.Contains("soundbar") || combined.Contains("beats"))
            return DeviceCategory.Audio;

        if (combined.Contains("controller") || combined.Contains("gamepad") || combined.Contains("xbox") || combined.Contains("dualsense") || combined.Contains("dualshock") || combined.Contains("joy-con"))
            return DeviceCategory.Gamepad;

        return DeviceCategory.Other;
    }

    private static ulong ParseBluetoothAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return 0;
        var hex = address.Replace(":", "").Replace("-", "").Trim();
        return ulong.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var val) ? val : 0;
    }

    public async Task<bool> DisconnectDeviceAsync(BluetoothDeviceInfo device)
    {
        var addr = device.BluetoothAddress;
        if (addr == 0) return false;

        var sent = await Task.Run(() => TryDisconnectViaRadio(addr));
        await Task.Delay(700);
        await RefreshAsync();
        return sent;
    }

    private static bool TryDisconnectViaRadio(ulong bluetoothAddress)
    {
        const uint IOCTL_BTH_DISCONNECT_DEVICE = 0x0041000C;
        var searchParams = new BLUETOOTH_FIND_RADIO_PARAMS
        {
            dwSize = (uint)Marshal.SizeOf<BLUETOOTH_FIND_RADIO_PARAMS>()
        };

        var hFind = BluetoothFindFirstRadio(ref searchParams, out var hRadio);
        if (hFind == IntPtr.Zero) return false;

        var anySuccess = false;
        try
        {
            do
            {
                if (hRadio != IntPtr.Zero)
                {
                    try
                    {
                        var addr = bluetoothAddress;
                        if (DeviceIoControl(
                                hRadio,
                                IOCTL_BTH_DISCONNECT_DEVICE,
                                ref addr,
                                (uint)Marshal.SizeOf<ulong>(),
                                IntPtr.Zero,
                                0,
                                out _,
                                IntPtr.Zero))
                        {
                            anySuccess = true;
                        }
                    }
                    finally
                    {
                        CloseHandle(hRadio);
                    }
                }
            }
            while (BluetoothFindNextRadio(hFind, out hRadio));
        }
        finally
        {
            BluetoothFindRadioClose(hFind);
        }

        return anySuccess;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BLUETOOTH_FIND_RADIO_PARAMS
    {
        public uint dwSize;
    }

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern IntPtr BluetoothFindFirstRadio(ref BLUETOOTH_FIND_RADIO_PARAMS pbtfrp, out IntPtr phRadio);

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern bool BluetoothFindNextRadio(IntPtr hFind, out IntPtr phRadio);

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern bool BluetoothFindRadioClose(IntPtr hFind);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice,
        uint dwIoControlCode,
        ref ulong lpInBuffer,
        uint nInBufferSize,
        IntPtr lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pollTimer?.Dispose();
        _refreshLock.Dispose();
    }
}
