using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace MoonUI.Services;

public static class SettingsService
{
    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MoonUI"
    );

    private static readonly string SettingsFilePath = Path.Combine(SettingsDirectory, "settings.json");

    private static readonly string LegacySettingsFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "moonui_settings.txt"
    );

    private static readonly Lock SyncLock = new();
    private static Timer? _debounceTimer;

    public static UserSettings Current { get; private set; } = new();

    public static event Action<UserSettings>? SettingsChanged;

    public static void Load()
    {
        lock (SyncLock)
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    string json = File.ReadAllText(SettingsFilePath);
                    Current = JsonSerializer.Deserialize<UserSettings>(json) ?? new UserSettings();
                }
                else if (File.Exists(LegacySettingsFilePath))
                {
                    Current = MigrateLegacySettings();
                    Save();
                }
                else
                {
                    Current = new UserSettings();
                    Save();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Fehler beim Laden der Einstellungen: {ex.Message}");
                Current = new UserSettings();
            }
        }
    }

    private static UserSettings MigrateLegacySettings()
    {
        var settings = new UserSettings();
        try
        {
            string[] lines = File.ReadAllLines(LegacySettingsFilePath);
            if (lines.Length >= 3)
            {
                string hex = lines[0].Trim();
                if (!string.IsNullOrEmpty(hex)) settings.BgHex = hex;

                if (double.TryParse(lines[1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double opacity))
                {
                    settings.Opacity = opacity;
                }

                if (double.TryParse(lines[2], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double radius))
                {
                    settings.CornerRadius = radius;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Fehler bei Legacy-Migration: {ex.Message}");
        }
        return settings;
    }

    public static void Save()
    {
        lock (SyncLock)
        {
            try
            {
                if (!Directory.Exists(SettingsDirectory))
                {
                    Directory.CreateDirectory(SettingsDirectory);
                }

                var options = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(Current, options);
                File.WriteAllText(SettingsFilePath, json);

                SettingsChanged?.Invoke(Current);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Fehler beim Speichern der Einstellungen: {ex.Message}");
            }
        }
    }

    public static void SaveDebounced(int delayMs = 300)
    {
        lock (SyncLock)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = new Timer(_ =>
            {
                Save();
            }, null, delayMs, Timeout.Infinite);
        }
    }
}
