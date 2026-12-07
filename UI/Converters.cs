using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace AccessoriesStat.UI;

public class BatteryLevelToBrushConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var level = values.Length > 0 ? values[0] as int? : null;
        var isConnected = values.Length > 1 && values[1] is bool b && b;
        var threshold = values.Length > 2 && values[2] is int t ? t : 20;

        if (!isConnected || !level.HasValue)
            return new SolidColorBrush(Color.FromRgb(138, 138, 138));

        if (level.Value <= threshold)
            return new SolidColorBrush(Color.FromRgb(239, 68, 68)); // Red

        if (level.Value <= Math.Max(threshold + 15, 35))
            return new SolidColorBrush(Color.FromRgb(245, 158, 11)); // Amber

        return new SolidColorBrush(Color.FromRgb(34, 197, 94)); // Green
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public class BoolToPinBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var isPinned = value is bool b && b;
        if (isPinned)
            return System.Windows.Application.Current.TryFindResource("AccentBrush") as Brush
                   ?? new SolidColorBrush(Color.FromRgb(96, 205, 255));

        return System.Windows.Application.Current.TryFindResource("SecondaryText") as Brush
               ?? new SolidColorBrush(Color.FromRgb(160, 160, 160));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public class BatteryToWidthConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not int level || values[1] is not double totalWidth)
            return 0.0;

        if (totalWidth <= 0) return 0.0;
        return Math.Max(0.0, totalWidth * Math.Clamp(level, 0, 100) / 100.0);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
