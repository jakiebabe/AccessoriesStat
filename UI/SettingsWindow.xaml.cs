using System.Windows;
using System.Windows.Controls;
using AccessoriesStat.Models;
using AccessoriesStat.Services;

namespace AccessoriesStat.UI;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _settingsService;
    private readonly ThemeService _themeService;

    public SettingsWindow(SettingsService settingsService, ThemeService themeService)
    {
        InitializeComponent();
        _settingsService = settingsService;
        _themeService = themeService;

        SourceInitialized += (_, _) => _themeService.ApplyWindowChrome(this, useAcrylic: false);
        LoadFromSettings();
    }

    private void LoadFromSettings()
    {
        var s = _settingsService.Settings;

        NumericStyleRadio.IsChecked = s.TrayIconStyle == TrayIconStyle.Numeric;
        BatteryBarStyleRadio.IsChecked = s.TrayIconStyle == TrayIconStyle.BatteryBar;

        NotificationsCheck.IsChecked = s.NotificationsEnabled;
        ThresholdSlider.Value = Math.Clamp(s.LowBatteryThreshold, 5, 40);
        ThresholdValueText.Text = $"{(int)ThresholdSlider.Value}%";

        ShowDisconnectedCheck.IsChecked = s.ShowDisconnectedDevices;
        StartWithWindowsCheck.IsChecked = s.StartWithWindows;

        var selectedIdx = s.RefreshIntervalSeconds switch
        {
            <= 30 => 0,
            <= 60 => 1,
            <= 120 => 2,
            _ => 3
        };
        RefreshIntervalCombo.SelectedIndex = selectedIdx;
    }

    private void ThresholdSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ThresholdValueText is not null)
            ThresholdValueText.Text = $"{(int)e.NewValue}%";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var s = _settingsService.Settings;
        s.TrayIconStyle = BatteryBarStyleRadio.IsChecked == true ? TrayIconStyle.BatteryBar : TrayIconStyle.Numeric;
        s.NotificationsEnabled = NotificationsCheck.IsChecked == true;
        s.LowBatteryThreshold = (int)ThresholdSlider.Value;
        s.ShowDisconnectedDevices = ShowDisconnectedCheck.IsChecked == true;
        s.StartWithWindows = StartWithWindowsCheck.IsChecked == true;

        if (RefreshIntervalCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var sec))
            s.RefreshIntervalSeconds = sec;

        _settingsService.Save();
        DialogResult = true;
    }
}
