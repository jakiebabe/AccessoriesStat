using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using AccessoriesStat.Models;
using AccessoriesStat.Services;

namespace AccessoriesStat.UI;

public partial class FlyoutWindow : Window
{
    private readonly BluetoothMonitorService _monitorService;
    private readonly SettingsService _settingsService;
    private readonly ThemeService _themeService;
    private readonly TrayIconManager _trayIconManager;
    private DateTime _lastDeactivatedUtc = DateTime.MinValue;
    private bool _suppressDeactivate;
    private bool _isDisconnectedExpanded;

    public int LowBatteryThreshold => _settingsService.Settings.LowBatteryThreshold;

    public event EventHandler? OpenSettingsRequested;

    public FlyoutWindow(
        BluetoothMonitorService monitorService,
        SettingsService settingsService,
        ThemeService themeService,
        TrayIconManager trayIconManager)
    {
        InitializeComponent();
        DataContext = this;

        _monitorService = monitorService;
        _settingsService = settingsService;
        _themeService = themeService;
        _trayIconManager = trayIconManager;

        SizeChanged += (_, _) => PositionAboveTaskbar();
        UpdateDisconnectedToggleVisual();
    }

    public void ToggleFlyout()
    {
        if (IsVisible)
        {
            Hide();
            return;
        }

        // Prevent immediate re-open when clicking the tray icon dismissed the flyout
        if ((DateTime.UtcNow - _lastDeactivatedUtc).TotalMilliseconds < 250)
            return;

        UpdateDevices(_monitorService.Devices);
        PositionAboveTaskbar();
        Show();
        Activate();
        Focus();

        // Trigger a fresh background poll when user opens the flyout
        _ = _monitorService.RefreshAsync();
    }

    public void UpdateDevices(IReadOnlyList<BluetoothDeviceInfo> allDevices)
    {
        var connected = allDevices.Where(d => d.IsConnected).ToList();
        var disconnected = allDevices.Where(d => !d.IsConnected).ToList();

        ConnectedList.ItemsSource = connected;
        ConnectedCountText.Text = connected.Count.ToString();

        var showDisconnected = _settingsService.Settings.ShowDisconnectedDevices;
        DisconnectedList.ItemsSource = disconnected;
        DisconnectedHeaderText.Text = $"DISCONNECTED ({disconnected.Count})";
        DisconnectedSection.Visibility = showDisconnected && disconnected.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        ApplyDisconnectedExpandState();

        var totalShown = connected.Count + (showDisconnected ? disconnected.Count : 0);
        EmptyState.Visibility = totalShown == 0 ? Visibility.Visible : Visibility.Collapsed;

        LastUpdatedText.Text = $"Updated {DateTime.Now:h:mm:ss tt}";
        UpdateDisconnectedToggleVisual();
    }

    private void ToggleDisconnectedExpand_Click(object sender, RoutedEventArgs e)
    {
        _isDisconnectedExpanded = !_isDisconnectedExpanded;
        ApplyDisconnectedExpandState();
    }

    private void ApplyDisconnectedExpandState()
    {
        DisconnectedList.Visibility = _isDisconnectedExpanded ? Visibility.Visible : Visibility.Collapsed;
        DisconnectedChevron.Text = _isDisconnectedExpanded ? "\uE70D" : "\uE76C";
    }

    private void PositionAboveTaskbar()
    {
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - ActualWidth - 4;
        Top = workArea.Bottom - ActualHeight - 4;
    }

    private void UpdateDisconnectedToggleVisual()
    {
        var show = _settingsService.Settings.ShowDisconnectedDevices;
        ToggleDisconnectedGlyph.Opacity = show ? 1.0 : 0.45;
        ToggleDisconnectedBtn.ToolTip = show
            ? "Showing disconnected devices (click to hide)"
            : "Hiding disconnected devices (click to show)";
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (_suppressDeactivate) return;
        _lastDeactivatedUtc = DateTime.UtcNow;
        Hide();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Hide();
    }

    private void ToggleDisconnected_Click(object sender, RoutedEventArgs e)
    {
        _settingsService.Settings.ShowDisconnectedDevices = !_settingsService.Settings.ShowDisconnectedDevices;
        _settingsService.Save();
        UpdateDevices(_monitorService.Devices);
        _trayIconManager.UpdateDevices(_monitorService.Devices);
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshBtn.IsEnabled = false;
        LastUpdatedText.Text = "Refreshing...";
        try
        {
            await _monitorService.RefreshAsync();
        }
        finally
        {
            RefreshBtn.IsEnabled = true;
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void PinDevice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not BluetoothDeviceInfo device)
            return;

        device.IsPinned = !device.IsPinned;
        var pref = _settingsService.GetOrCreateDevicePreference(device.Id, device.Name);
        pref.IsPinned = device.IsPinned;
        _settingsService.Save();
        _trayIconManager.UpdateDevices(_monitorService.Devices);
    }

    private void RenameDevice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not BluetoothDeviceInfo device)
            return;

        _suppressDeactivate = true;
        try
        {
            var dlg = new RenameDialog(device.Name, device.CustomName, _themeService);
            if (dlg.ShowDialog() == true)
            {
                device.CustomName = dlg.CustomName;
                var pref = _settingsService.GetOrCreateDevicePreference(device.Id, device.Name);
                pref.CustomName = dlg.CustomName;
                _settingsService.Save();
                _trayIconManager.UpdateDevices(_monitorService.Devices);
                UpdateDevices(_monitorService.Devices);
            }
        }
        finally
        {
            _suppressDeactivate = false;
        }
    }

    private async void DisconnectDevice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not BluetoothDeviceInfo device)
            return;

        btn.IsEnabled = false;
        LastUpdatedText.Text = $"Disconnecting {device.DisplayName}...";
        try
        {
            await _monitorService.DisconnectDeviceAsync(device);
        }
        finally
        {
            btn.IsEnabled = true;
        }
    }

    private void OpenBluetoothSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
            Hide();
        }
        catch
        {
            // Ignore shell launch error
        }
    }
}
