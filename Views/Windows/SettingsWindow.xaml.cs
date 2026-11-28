using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MoonUI.Services;

namespace MoonUI.Views.Windows;

public partial class SettingsWindow : Window
{
    private bool _isInitialized;
    private double _currentScale = 1.0;

    public SettingsWindow()
    {
        InitializeComponent();
        LoadCurrentSettings();
        _isInitialized = true;
    }

    private void LoadCurrentSettings()
    {
        try
        {
            SettingsService.Load();
            var saved = SettingsService.Current;

            string configPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "MoonUI",
                "settings.json");
            SettingsPathTextBox.Text = configPath;

            OpacitySlider.Value = saved.Opacity > 0 ? saved.Opacity : 1.0;
            OpacityValText.Text = $"{(int)(OpacitySlider.Value * 100)}%";

            RadiusSlider.Value = saved.CornerRadius >= 0 ? saved.CornerRadius : 16;
            RadiusValText.Text = $"{(int)RadiusSlider.Value}px";

            _currentScale = saved.IslandScale > 0 ? saved.IslandScale : 1.0;
            UpdateScaleLabel();
            
            bool isLight = string.Equals(saved.BgHex, "#FFF5F7FA", StringComparison.OrdinalIgnoreCase);
            ThemeToggle.IsChecked = isLight;
            ApplyThemeDictionary(isLight);
            UpdateThemeLabel(isLight);

            string hex = string.IsNullOrWhiteSpace(saved.SettingsBgHex) ? "#5D6D7E" : saved.SettingsBgHex;
            string normalizedHex = NormalizeHex(hex);
            AccentHexTextBox.Text = normalizedHex;
            ApplyAccentColor(normalizedHex);

            SnowToggle.IsChecked = saved.EnableSnowOverlay;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Fehler beim Laden der Einstellungen: {ex.Message}");
        }
    }

    private static void ApplyThemeDictionary(bool isLight)
    {
        var merged = Application.Current.Resources.MergedDictionaries;
        var themeUri = new Uri(
            isLight ? "Resources/Themes/LightTheme.xaml" : "Resources/Themes/DarkTheme.xaml",
            UriKind.Relative);

        for (int i = merged.Count - 1; i >= 0; i--)
        {
            var source = merged[i].Source?.OriginalString;
            if (!string.IsNullOrEmpty(source) && source.Contains("Themes/", StringComparison.OrdinalIgnoreCase))
            {
                merged.RemoveAt(i);
            }
        }

        merged.Add(new ResourceDictionary { Source = themeUri });
    }

    private static string NormalizeHex(string raw)
    {
        string trimmed = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed)) return "#5D6D7E";
        return trimmed.StartsWith('#') ? trimmed : "#" + trimmed;
    }

    private void ApplyAccentColor(string hex)
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            Application.Current.Resources["AccentBrush"] = brush;
            AccentSwatch.Fill = brush;
        }
        catch
        {
        }
    }

    private void UpdateThemeLabel(bool isLight)
    {
        ThemeModeStatusText.Text = isLight ? "Aktuell aktiv: Lightmode" : "Aktuell aktiv: Darkmode";
    }

    private void UpdateScaleLabel()
    {
        ScaleValText.Text = _currentScale.ToString("0.0", CultureInfo.InvariantCulture);
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void ThemeToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized) return;

        bool isLight = ThemeToggle.IsChecked == true;
        ApplyThemeDictionary(isLight);
        UpdateThemeLabel(isLight);
        
        ApplyAccentColor(NormalizeHex(AccentHexTextBox.Text));
        
        string targetBgHex = isLight ? "#FFF5F7FA" : "#FF111215";
        string targetBorderHex = isLight ? "#FFD6DCE5" : "#33FFFFFF";
        SettingsService.Current.BgHex = targetBgHex;
        SettingsService.Current.BorderHex = targetBorderHex;

        if (Owner is MainWindow mainWin)
        {
            mainWin.ApplyDesignTweaks(
                SettingsService.Current.Opacity,
                SettingsService.Current.CornerRadius,
                targetBgHex,
                targetBorderHex,
                save: false);
        }

        SettingsService.SaveDebounced();
    }

    private void AccentHexTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isInitialized) return;
        string hex = NormalizeHex(AccentHexTextBox.Text);
        ApplyAccentColor(hex);
    }

    private void ResetAccent_Click(object sender, RoutedEventArgs e)
    {
        const string defaultHex = "#5D6D7E";
        AccentHexTextBox.Text = defaultHex;
        ApplyAccentColor(defaultHex);
        SettingsService.Current.SettingsBgHex = defaultHex;
        SettingsService.Save();
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_isInitialized) return;
        OpacityValText.Text = $"{(int)(OpacitySlider.Value * 100)}%";
        SettingsService.Current.Opacity = OpacitySlider.Value;
        SettingsService.SaveDebounced();
        PushDesignToMainWindow(save: false);
    }

    private void RadiusSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_isInitialized) return;
        RadiusValText.Text = $"{(int)RadiusSlider.Value}px";
        SettingsService.Current.CornerRadius = RadiusSlider.Value;
        SettingsService.SaveDebounced();
        PushDesignToMainWindow(save: false);
    }

    private void ScaleMinus_Click(object sender, RoutedEventArgs e)
    {
        _currentScale = Math.Max(0.8, Math.Round(_currentScale - 0.1, 1));
        UpdateScaleLabel();
        SettingsService.Current.IslandScale = _currentScale;
        SettingsService.SaveDebounced();
        if (Owner is MainWindow mainWin)
            mainWin.ApplyIslandScale(_currentScale);
    }

    private void ScalePlus_Click(object sender, RoutedEventArgs e)
    {
        _currentScale = Math.Min(1.5, Math.Round(_currentScale + 0.1, 1));
        UpdateScaleLabel();
        SettingsService.Current.IslandScale = _currentScale;
        SettingsService.SaveDebounced();
        if (Owner is MainWindow mainWin)
            mainWin.ApplyIslandScale(_currentScale);
    }

    private void ApplyNowButton_Click(object sender, RoutedEventArgs e)
    {
        string accentHex = NormalizeHex(AccentHexTextBox.Text);
        try
        {
            ColorConverter.ConvertFromString(accentHex);
            SettingsService.Current.SettingsBgHex = accentHex;
            ApplyAccentColor(accentHex);
        }
        catch
        {
        }

        SettingsService.Current.Opacity = OpacitySlider.Value;
        SettingsService.Current.CornerRadius = RadiusSlider.Value;
        SettingsService.Current.IslandScale = _currentScale;
        SettingsService.Save();
        PushDesignToMainWindow(save: false);
    }

    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "MoonUI");
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ordner konnte nicht geöffnet werden: {ex.Message}", "Hinweis", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void SnowToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized) return;
        bool enabled = SnowToggle.IsChecked == true;
        SettingsService.Current.EnableSnowOverlay = enabled;
        SettingsService.SaveDebounced();

        if (Owner is MainWindow mainWin)
            mainWin.SetSnowOverlayEnabled(enabled);
    }

    private void PushDesignToMainWindow(bool save)
    {
        if (Owner is MainWindow mainWin)
        {
            mainWin.ApplyDesignTweaks(
                SettingsService.Current.Opacity,
                SettingsService.Current.CornerRadius,
                SettingsService.Current.BgHex,
                SettingsService.Current.BorderHex,
                save: save);
            mainWin.ApplyIslandScale(_currentScale);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        string accentHex = NormalizeHex(AccentHexTextBox.Text);
        try
        {
            ColorConverter.ConvertFromString(accentHex);
            SettingsService.Current.SettingsBgHex = accentHex;
            ApplyAccentColor(accentHex);
        }
        catch
        {
            // Ignorieren
        }

        SettingsService.Save();
        Close();
    }
}