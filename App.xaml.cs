using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using MoonUI.Services;
using MoonUI.ViewModels;
using MoonUI.Views.Windows;

namespace MoonUI;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        SettingsService.Load();
        ApplyThemeResources();

        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();

        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<GoogleCalendarService>();
        services.AddTransient<MainWindowViewModel>();
        services.AddTransient<MainWindow>();
    }

    public static void ApplyThemeResources()
    {
        if (Current == null) return;

        bool isLight = string.Equals(
            SettingsService.Current.BgHex,
            "#FFF5F7FA",
            StringComparison.OrdinalIgnoreCase);

        var merged = Current.Resources.MergedDictionaries;
        var darkUri = new Uri("Resources/Themes/DarkTheme.xaml", UriKind.Relative);
        
        for (int i = merged.Count - 1; i >= 0; i--)
        {
            var source = merged[i].Source?.OriginalString;
            if (!string.IsNullOrEmpty(source) &&
                source.Contains("Themes/", StringComparison.OrdinalIgnoreCase))
            {
                merged.RemoveAt(i);
            }
        }
        
        merged.Add(new ResourceDictionary { Source = darkUri });
        
        if (isLight)
        {
            try
            {
                var lightUri = new Uri("Resources/Themes/LightTheme.xaml", UriKind.Relative);
                merged.Add(new ResourceDictionary { Source = lightUri });
            }
            catch
            {
                Current.Resources["IslandBackgroundBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFF4F5F7"));
                Current.Resources["SurfaceBrush"] = new SolidColorBrush(Colors.White);
                Current.Resources["SurfaceElevatedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFF1F3F5"));
                Current.Resources["SurfaceHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFE5E9EE"));
                Current.Resources["TextPrimaryBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF111827"));
                Current.Resources["TextSecondaryBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF374151"));
                Current.Resources["TextMutedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF6B7280"));
                Current.Resources["BorderMutedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFE2E6EC"));
            }
        }
    }
}