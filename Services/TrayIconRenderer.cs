using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using AccessoriesStat.Models;
using Microsoft.Win32;

namespace AccessoriesStat.Services;

public static class TrayIconRenderer
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private const int Size = 32;

    public static bool IsTaskbarLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("SystemUsesLightTheme");
            return val is int i && i == 1;
        }
        catch
        {
            return false;
        }
    }

    public static Icon CreateMainIcon(int? lowestBattery, int lowThreshold)
    {
        using var bmp = new Bitmap(Size, Size);
        using var g = Graphics.FromImage(bmp);
        ConfigureGraphics(g);

        var isLight = IsTaskbarLight();
        var accentColor = lowestBattery.HasValue
            ? GetLevelColor(lowestBattery.Value, lowThreshold, true, isLight)
            : (isLight ? Color.FromArgb(0, 103, 192) : Color.FromArgb(96, 205, 255));

        // Rounded badge background
        using (var bgBrush = new SolidBrush(Color.FromArgb(isLight ? 30 : 45, accentColor)))
        using (var path = CreateRoundedRect(new RectangleF(1, 1, Size - 2, Size - 2), 7))
        {
            g.FillPath(bgBrush, path);
        }

        // Crisp Bluetooth rune in center
        using var pen = new Pen(accentColor, 2.6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        var cx = Size / 2f;
        var top = 5f;
        var bot = Size - 5f;
        var mid = Size / 2f;

        // Vertical spine + diamond loops
        g.DrawLine(pen, cx, top, cx, bot);
        g.DrawLine(pen, cx, top, cx + 6.5f, top + 5.5f);
        g.DrawLine(pen, cx + 6.5f, top + 5.5f, cx - 5.5f, mid + 4.5f);
        g.DrawLine(pen, cx, bot, cx + 6.5f, bot - 5.5f);
        g.DrawLine(pen, cx + 6.5f, bot - 5.5f, cx - 5.5f, mid - 4.5f);

        return BitmapToIcon(bmp);
    }

    public static Icon CreateDeviceIcon(BluetoothDeviceInfo device, TrayIconStyle style, int lowThreshold)
    {
        return style == TrayIconStyle.BatteryBar
            ? CreateBatteryBarIcon(device, lowThreshold)
            : CreateNumericIcon(device, lowThreshold);
    }

    private static Icon CreateNumericIcon(BluetoothDeviceInfo device, int lowThreshold)
    {
        using var bmp = new Bitmap(Size, Size);
        using var g = Graphics.FromImage(bmp);
        ConfigureGraphics(g);

        var isLight = IsTaskbarLight();
        var level = device.EffectiveBatteryLevel;
        var textColor = level.HasValue
            ? GetLevelColor(level.Value, lowThreshold, device.IsConnected, isLight)
            : (isLight ? Color.FromArgb(120, 120, 120) : Color.FromArgb(150, 150, 150));

        var text = level.HasValue ? level.Value.ToString() : "--";

        // Pick font size based on digit count so 100 fits cleanly without clipping
        var fontSize = text.Length >= 3 ? 13.5f : 18.5f;
        using var font = new Font("Segoe UI Variable Text", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(textColor);

        var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip
        };

        g.DrawString(text, font, brush, new RectangleF(-2, 0, Size + 4, Size - 4), sf);

        // Subtle progress underline at bottom of icon
        var barY = Size - 4f;
        var barW = Size - 6f;
        using (var trackBrush = new SolidBrush(Color.FromArgb(isLight ? 55 : 65, textColor)))
        {
            g.FillRectangle(trackBrush, 3f, barY, barW, 3f);
        }

        if (level.HasValue)
        {
            var fillW = Math.Max(2f, barW * (level.Value / 100f));
            using var fillBrush = new SolidBrush(textColor);
            g.FillRectangle(fillBrush, 3f, barY, fillW, 3f);
        }

        return BitmapToIcon(bmp);
    }

    private static Icon CreateBatteryBarIcon(BluetoothDeviceInfo device, int lowThreshold)
    {
        using var bmp = new Bitmap(Size, Size);
        using var g = Graphics.FromImage(bmp);
        ConfigureGraphics(g);

        var isLight = IsTaskbarLight();
        var level = device.EffectiveBatteryLevel;
        var fillColor = level.HasValue
            ? GetLevelColor(level.Value, lowThreshold, device.IsConnected, isLight)
            : Color.Gray;

        var outlineColor = device.IsConnected
            ? (isLight ? Color.FromArgb(35, 35, 35) : Color.FromArgb(235, 235, 235))
            : Color.FromArgb(130, 130, 130);

        // Vertical battery body (centered)
        var bodyRect = new RectangleF(7, 6, 18, 24);
        var capRect = new RectangleF(12, 2, 8, 4);

        using (var capBrush = new SolidBrush(outlineColor))
        {
            g.FillRectangle(capBrush, capRect);
        }

        // Fill level from bottom up
        if (level.HasValue && level.Value > 0)
        {
            var innerMaxH = bodyRect.Height - 6f;
            var fillH = Math.Max(2f, innerMaxH * (level.Value / 100f));
            var fillY = bodyRect.Bottom - 3f - fillH;
            using var fillBrush = new SolidBrush(fillColor);
            g.FillRectangle(fillBrush, bodyRect.Left + 3f, fillY, bodyRect.Width - 6f, fillH);
        }

        using (var pen = new Pen(outlineColor, 2.2f))
        using (var path = CreateRoundedRect(bodyRect, 3.5f))
        {
            g.DrawPath(pen, path);
        }

        return BitmapToIcon(bmp);
    }

    private static Color GetLevelColor(int level, int lowThreshold, bool isConnected, bool isLightTaskbar)
    {
        if (!isConnected)
            return isLightTaskbar ? Color.FromArgb(115, 115, 115) : Color.FromArgb(145, 145, 145);

        if (level <= lowThreshold)
            return Color.FromArgb(239, 68, 68); // Red

        if (level <= Math.Max(lowThreshold + 15, 35))
            return isLightTaskbar ? Color.FromArgb(217, 119, 6) : Color.FromArgb(251, 191, 36); // Amber

        return isLightTaskbar ? Color.FromArgb(22, 163, 74) : Color.FromArgb(74, 222, 128); // Green
    }

    private static void ConfigureGraphics(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);
    }

    private static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2f;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Icon BitmapToIcon(Bitmap bmp)
    {
        var hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }
}
