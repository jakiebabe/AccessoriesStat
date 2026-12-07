using System.Windows;
using AccessoriesStat.Services;

namespace AccessoriesStat.UI;

public partial class RenameDialog : Window
{
    public string? CustomName { get; private set; }

    public RenameDialog(string originalName, string? currentCustomName, ThemeService themeService)
    {
        InitializeComponent();
        OriginalNameText.Text = $"Original name: {originalName}";
        NicknameBox.Text = currentCustomName ?? originalName;

        SourceInitialized += (_, _) => themeService.ApplyWindowChrome(this, useAcrylic: false);
        Loaded += (_, _) =>
        {
            NicknameBox.Focus();
            NicknameBox.SelectAll();
        };
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        CustomName = null;
        DialogResult = true;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var trimmed = NicknameBox.Text.Trim();
        CustomName = string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
        DialogResult = true;
    }
}
