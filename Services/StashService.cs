using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace MoonUI.Services;

public static class StashService
{
    private static readonly string StashDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MoonUI"
    );

    private static readonly string StashFilePath = Path.Combine(StashDirectory, "stash.json");

    private static readonly string LegacyStashFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MoonIsland",
        "stash.json"
    );

    private static readonly Lock SyncLock = new();
    private static List<StashItem> _items = [];

    public static IReadOnlyList<StashItem> Items
    {
        get
        {
            lock (SyncLock) return [.. _items];
        }
    }

    public static event Action? StashUpdated;

    static StashService()
    {
        Load();
    }

    public static void Load()
    {
        lock (SyncLock)
        {
            try
            {
                if (File.Exists(StashFilePath))
                {
                    string json = File.ReadAllText(StashFilePath);
                    _items = JsonSerializer.Deserialize<List<StashItem>>(json) ?? [];
                    return;
                }

                if (File.Exists(LegacyStashFilePath))
                {
                    string json = File.ReadAllText(LegacyStashFilePath);
                    _items = JsonSerializer.Deserialize<List<StashItem>>(json) ?? [];
                    SaveInternal();
                    return;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Stash konnte nicht geladen werden: {ex.Message}");
            }

            _items = [];
        }
    }

    private static void SaveInternal()
    {
        try
        {
            if (!Directory.Exists(StashDirectory))
            {
                Directory.CreateDirectory(StashDirectory);
            }

            string json = JsonSerializer.Serialize(_items, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(StashFilePath, json);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Stash konnte nicht gespeichert werden: {ex.Message}");
        }
    }

    public static void AddText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        string trimmed = text.Trim();

        lock (SyncLock)
        {
            if (_items.Count > 0 && _items[0].Type == StashItemType.Text && _items[0].Content == trimmed)
                return;

            string preview = trimmed.Replace("\r", " ").Replace("\n", " ");
            if (preview.Length > 55) preview = preview[..55] + "...";

            _items.Insert(0, new StashItem
            {
                Type = StashItemType.Text,
                Title = preview,
                Content = trimmed
            });

            TrimAndSave();
        }

        StashUpdated?.Invoke();
    }

    public static void AddFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || (!File.Exists(filePath) && !Directory.Exists(filePath)))
            return;

        lock (SyncLock)
        {
            if (_items.Count > 0 && _items[0].Type == StashItemType.File &&
                _items[0].Content.Equals(filePath, StringComparison.OrdinalIgnoreCase))
                return;

            _items.Insert(0, new StashItem
            {
                Type = StashItemType.File,
                Title = Path.GetFileName(filePath),
                Content = filePath
            });

            TrimAndSave();
        }

        StashUpdated?.Invoke();
    }

    public static void RemoveItem(StashItem item)
    {
        lock (SyncLock)
        {
            _items.RemoveAll(x => x.Id == item.Id);
            SaveInternal();
        }

        StashUpdated?.Invoke();
    }

    public static void ClearAll()
    {
        lock (SyncLock)
        {
            _items.Clear();
            SaveInternal();
        }

        StashUpdated?.Invoke();
    }

    public static List<StashItem> GetRecent(int count = 3)
    {
        lock (SyncLock)
        {
            return _items.Take(count).ToList();
        }
    }

    private static void TrimAndSave()
    {
        if (_items.Count > 30)
        {
            _items = _items.Take(30).ToList();
        }

        SaveInternal();
    }
}
