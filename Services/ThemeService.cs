using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using AccessoriesStat.Models;
using Microsoft.Win32;
using Color = System.Windows.Media.Color;

namespace AccessoriesStat.Services;

public class ThemeService : IDisposable
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const int DWMWCP_ROUND = 2;
    private const int DWMSBT_TRANSIENTWINDOW = 3; // Acrylic backdrop for flyouts

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly SettingsService _settingsService;

    public bool IsDarkMode { get; private set; }

    public event EventHandler? ThemeChanged;

    public ThemeService(SettingsService settingsService)
    {
        _settingsService = settingsService;
        IsDarkMode = ResolveIsDarkMode();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    private bool ResolveIsDarkMode() => _settingsService.Settings.Theme switch
    {
        AppTheme.Dark => true,
        AppTheme.Light => false,
        _ => DetectWindowsDarkMode()
    };

    public void RefreshTheme()
    {
        var isDark = ResolveIsDarkMode();
        if (isDark == IsDarkMode) return;

        IsDarkMode = isDark;
        ApplyAppResources();
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && _settingsService.Settings.Theme == AppTheme.System)
        {
            var isDark = DetectWindowsDarkMode();
            if (isDark != IsDarkMode)
            {
                IsDarkMode = isDark;
                System.Windows.Application.Current?.Dispatcher.Invoke(() =>
                {
                    ApplyAppResources();
                    ThemeChanged?.Invoke(this, EventArgs.Empty);
                });
            }
        }
    }

    public static bool DetectWindowsDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            return val is int i && i == 0;
        }
        catch
        {
            return true;
        }
    }

    public void ApplyAppResources()
    {
        var res = System.Windows.Application.Current?.Resources;
        if (res is null) return;

        if (IsDarkMode)
        {
            SetBrush(res, "SurfaceBg", Color.FromArgb(242, 32, 32, 32));
            SetBrush(res, "CardBg", Color.FromArgb(255, 43, 43, 43));
            SetBrush(res, "CardHoverBg", Color.FromArgb(255, 53, 53, 53));
            SetBrush(res, "BorderBrushColor", Color.FromArgb(65, 255, 255, 255));
            SetBrush(res, "PrimaryText", Color.FromRgb(245, 245, 245));
            SetBrush(res, "SecondaryText", Color.FromRgb(166, 166, 166));
            SetBrush(res, "MutedText", Color.FromRgb(120, 120, 120));
            SetBrush(res, "AccentBrush", Color.FromRgb(96, 205, 255));
            SetBrush(res, "TrackBg", Color.FromArgb(45, 255, 255, 255));
            SetBrush(res, "IconButtonHoverBg", Color.FromArgb(30, 255, 255, 255));
        }
        else
        {
            SetBrush(res, "SurfaceBg", Color.FromArgb(246, 243, 243, 243));
            SetBrush(res, "CardBg", Color.FromArgb(255, 255, 255, 255));
            SetBrush(res, "CardHoverBg", Color.FromArgb(255, 248, 248, 248));
            SetBrush(res, "BorderBrushColor", Color.FromArgb(32, 0, 0, 0));
            SetBrush(res, "PrimaryText", Color.FromRgb(26, 26, 26));
            SetBrush(res, "SecondaryText", Color.FromRgb(96, 96, 96));
            SetBrush(res, "MutedText", Color.FromRgb(140, 140, 140));
            SetBrush(res, "AccentBrush", Color.FromRgb(0, 103, 192));
            SetBrush(res, "TrackBg", Color.FromArgb(24, 0, 0, 0));
            SetBrush(res, "IconButtonHoverBg", Color.FromArgb(18, 0, 0, 0));
        }
    }

    public void ApplyWindowChrome(Window window, bool useAcrylic = false)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int dark = IsDarkMode ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

        int round = DWMWCP_ROUND;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

        if (useAcrylic)
        {
            int backdrop = DWMSBT_TRANSIENTWINDOW;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
        }
    }

    private static void SetBrush(ResourceDictionary res, string key, Color color)
    {
        res[key] = new SolidColorBrush(color);
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }
}
