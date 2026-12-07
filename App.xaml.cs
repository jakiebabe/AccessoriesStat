using System.Threading;
using System.Windows;
using AccessoriesStat.Services;
using AccessoriesStat.UI;

namespace AccessoriesStat;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private SettingsService? _settingsService;
    private ThemeService? _themeService;
    private TrayIconManager? _trayIconManager;
    private NotificationService? _notificationService;
    private BluetoothMonitorService? _monitorService;
    private FlyoutWindow? _flyoutWindow;
    private SettingsWindow? _settingsWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "AccessoriesStat_SingleInstance_Mutex", out var isNewInstance);
        if (!isNewInstance)
        {
            Shutdown();
            return;
        }

        _settingsService = new SettingsService();
        _themeService = new ThemeService(_settingsService);
        _themeService.ApplyAppResources();

        _trayIconManager = new TrayIconManager(_settingsService);
        _notificationService = new NotificationService(_settingsService, _trayIconManager);
        _monitorService = new BluetoothMonitorService(_settingsService);
        _flyoutWindow = new FlyoutWindow(_monitorService, _settingsService, _themeService, _trayIconManager);

        _monitorService.DevicesUpdated += (_, devices) =>
        {
            Dispatcher.Invoke(() =>
            {
                _trayIconManager.UpdateDevices(devices);
                _notificationService.CheckDevices(devices);
                if (_flyoutWindow.IsVisible)
                    _flyoutWindow.UpdateDevices(devices);
            });
        };

        _themeService.ThemeChanged += (_, _) =>
        {
            _trayIconManager.UpdateDevices(_monitorService.Devices);
        };

        _trayIconManager.ToggleFlyoutRequested += (_, _) => Dispatcher.Invoke(() => _flyoutWindow.ToggleFlyout());
        _trayIconManager.RefreshRequested += (_, _) => _ = _monitorService.RefreshAsync();
        _trayIconManager.OpenSettingsRequested += (_, _) => Dispatcher.Invoke(OpenSettings);
        _trayIconManager.ExitRequested += (_, _) => Dispatcher.Invoke(Shutdown);
        _flyoutWindow.OpenSettingsRequested += (_, _) => OpenSettings();

        _monitorService.Start();
    }

    private void OpenSettings()
    {
        if (_settingsService is null || _themeService is null || _monitorService is null || _trayIconManager is null || _flyoutWindow is null)
            return;

        if (_settingsWindow is not null && _settingsWindow.IsVisible)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settingsService, _themeService, _trayIconManager);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;

        if (_settingsWindow.ShowDialog() == true)
        {
            _themeService.RefreshTheme();
            _ = _monitorService.RefreshAsync();
            _trayIconManager.UpdateDevices(_monitorService.Devices);
            _notificationService?.CheckDevices(_monitorService.Devices);
            if (_flyoutWindow.IsVisible)
                _flyoutWindow.UpdateDevices(_monitorService.Devices);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _monitorService?.Dispose();
        _trayIconManager?.Dispose();
        _themeService?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
