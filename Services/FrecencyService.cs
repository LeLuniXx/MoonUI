using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace MoonUI.Services;

public sealed class FrecencyEntry
{
    public int Count { get; set; } = 1;
    public DateTime LastLaunchedUtc { get; set; } = DateTime.UtcNow;
}

public static class FrecencyService
{
    private static readonly string StoragePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MoonUI",
        "frecency.json"
    );

    private static readonly ConcurrentDictionary<string, FrecencyEntry> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Lock SyncLock = new();
    private static Timer? _debounceTimer;

    static FrecencyService()
    {
        Load();
    }

    public static void Load()
    {
        lock (SyncLock)
        {
            try
            {
                if (File.Exists(StoragePath))
                {
                    string json = File.ReadAllText(StoragePath);
                    var loaded = JsonSerializer.Deserialize<ConcurrentDictionary<string, FrecencyEntry>>(json);
                    if (loaded != null)
                    {
                        foreach (var kvp in loaded)
                        {
                            Cache[kvp.Key] = kvp.Value;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Frecency Ladefehler: {ex.Message}");
            }
        }
    }

    public static void RecordLaunch(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        Cache.AddOrUpdate(
            path,
            _ => new FrecencyEntry { Count = 1, LastLaunchedUtc = DateTime.UtcNow },
            (_, existing) =>
            {
                existing.Count++;
                existing.LastLaunchedUtc = DateTime.UtcNow;
                return existing;
            });

        ScheduleSave();
    }

    public static int GetScoreBonus(string path)
    {
        if (!Cache.TryGetValue(path, out var entry)) return 0;

        int bonus = 0;
        var age = DateTime.UtcNow - entry.LastLaunchedUtc;

        // Recency Bonus
        if (age.TotalHours < 1) bonus += 60;
        else if (age.TotalHours < 24) bonus += 40;
        else if (age.TotalDays < 7) bonus += 20;
        else if (age.TotalDays < 30) bonus += 10;

        // Frequency Bonus (maximal 50 Punkte)
        bonus += Math.Min(entry.Count * 6, 50);

        return bonus;
    }

    private static void ScheduleSave()
    {
        lock (SyncLock)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = new Timer(_ => SaveImmediate(), null, 1500, Timeout.Infinite);
        }
    }

    private static void SaveImmediate()
    {
        lock (SyncLock)
        {
            try
            {
                string? dir = Path.GetDirectoryName(StoragePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonSerializer.Serialize(Cache, new JsonSerializerOptions { WriteIndented = false });
                File.WriteAllText(StoragePath, json);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Frecency Speicherfehler: {ex.Message}");
            }
        }
    }
}
