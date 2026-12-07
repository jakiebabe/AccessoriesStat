using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using AccessoriesStat.Models;
using Microsoft.Win32;

namespace AccessoriesStat.Services;

public class SettingsService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryName = "AccessoriesStat";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _settingsFilePath;

    public AppSettings Settings { get; private set; } = new();

    public event EventHandler? SettingsChanged;

    public SettingsService()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var folder = Path.Combine(appData, "AccessoriesStat");
        Directory.CreateDirectory(folder);
        _settingsFilePath = Path.Combine(folder, "settings.json");

        Load();
    }

    public void Load()
    {
        try
        {
            if (File.Exists(_settingsFilePath))
            {
                var json = File.ReadAllText(_settingsFilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    Settings = loaded;
                    Settings.Devices ??= new(StringComparer.OrdinalIgnoreCase);
                }
            }
        }
        catch
        {
            Settings = new AppSettings();
        }

        // Sync startup checkbox with actual registry state
        Settings.StartWithWindows = IsStartupEnabledInRegistry();
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(Settings, JsonOptions);
            File.WriteAllText(_settingsFilePath, json);
            ApplyStartupRegistry(Settings.StartWithWindows);
        }
        catch
        {
            // Ignore write errors on locked/readonly filesystem
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public DevicePreference GetOrCreateDevicePreference(string deviceId, string? knownName = null)
    {
        if (!Settings.Devices.TryGetValue(deviceId, out var pref))
        {
            pref = new DevicePreference { LastKnownName = knownName };
            Settings.Devices[deviceId] = pref;
        }
        else if (!string.IsNullOrWhiteSpace(knownName))
        {
            pref.LastKnownName = knownName;
        }

        return pref;
    }

    private static bool IsStartupEnabledInRegistry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false);
            var val = key?.GetValue(AppRegistryName) as string;
            return !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    private static void ApplyStartupRegistry(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true);
            if (key is null) return;

            if (enable)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(AppRegistryName, $"\"{exePath}\"");
                }
            }
            else
            {
                if (key.GetValue(AppRegistryName) is not null)
                    key.DeleteValue(AppRegistryName, false);
            }
        }
        catch
        {
            // Ignore registry permission issues
        }
    }
}
