using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MoonUI.Services;

public static class SystemSearchService
{
    private static readonly ConcurrentDictionary<string, SearchResultItem> AppIndex = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, SearchResultItem> FileIndex = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<FileSystemWatcher> Watchers = [];
    private static int _indexingState;

    public static bool IsIndexed => Volatile.Read(ref _indexingState) == 2;

    public static async Task InitializeAsync()
    {
        if (Interlocked.CompareExchange(ref _indexingState, 1, 0) != 0) return;

        try
        {
            await Task.Run(() =>
            {
                // 1. Zuerst Apps indizieren (Top-Priorität)
                string commonStartMenu = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu);
                string userStartMenu = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
                IndexStartMenuApps(commonStartMenu);
                IndexStartMenuApps(userStartMenu);

                // 2. Primäre Nutzerordner indizieren
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string downloads = Path.Combine(userProfile, "Downloads");

                SetupWatcher(desktop);
                SetupWatcher(documents);

                var primaryPaths = new[] { desktop, documents, downloads }
                    .Where(Directory.Exists)
                    .Distinct(StringComparer.OrdinalIgnoreCase);

                foreach (var path in primaryPaths)
                {
                    ScanDirectoryFast(path, CancellationToken.None, maxDepth: 2);
                }
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Search Index Fehler: {ex.Message}");
        }
        finally
        {
            Volatile.Write(ref _indexingState, 2);
        }
    }

    private static void IndexStartMenuApps(string startMenuPath)
    {
        if (!Directory.Exists(startMenuPath)) return;

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = true
        };

        foreach (var file in Directory.EnumerateFiles(startMenuPath, "*.lnk", options))
        {
            string appName = Path.GetFileNameWithoutExtension(file);
            if (!appName.Contains("Uninstall", StringComparison.OrdinalIgnoreCase) &&
                !appName.Contains("Deinstallieren", StringComparison.OrdinalIgnoreCase) &&
                !appName.Contains("Hilfe", StringComparison.OrdinalIgnoreCase) &&
                !appName.Contains("Help", StringComparison.OrdinalIgnoreCase))
            {
                AppIndex[file] = new SearchResultItem(appName, file, SearchItemKind.App);
            }
        }
    }

    private static void ScanDirectoryFast(string rootPath, CancellationToken ct, int maxDepth = 2)
    {
        var stack = new Stack<(string Path, int Depth)>();
        stack.Push((rootPath, 0));

        var dirOptions = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            AttributesToSkip = FileAttributes.System | FileAttributes.Hidden
        };

        while (stack.Count > 0 && !ct.IsCancellationRequested)
        {
            var (current, depth) = stack.Pop();

            try
            {
                string dirName = Path.GetFileName(current);
                if (!string.IsNullOrEmpty(dirName))
                {
                    FileIndex.TryAdd(current, new SearchResultItem(dirName, current, SearchItemKind.Folder));
                }

                foreach (var file in Directory.EnumerateFiles(current, "*", dirOptions))
                {
                    string fileName = Path.GetFileName(file);
                    bool isApp = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);

                    var item = new SearchResultItem(fileName, file, isApp ? SearchItemKind.App : SearchItemKind.File);
                    if (isApp)
                    {
                        AppIndex.TryAdd(file, item);
                    }
                    else
                    {
                        FileIndex.TryAdd(file, item);
                    }
                }

                if (depth < maxDepth)
                {
                    foreach (var subDir in Directory.EnumerateDirectories(current, "*", dirOptions))
                    {
                        string subName = Path.GetFileName(subDir);
                        if (!IsNoisyFolder(subName))
                        {
                            stack.Push((subDir, depth + 1));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Scan übersprungen ({current}): {ex.Message}");
            }
        }
    }

    private static bool IsNoisyFolder(string name) =>
        name.Equals("Temp", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Cache", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) ||
        name.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("obj", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("AppData", StringComparison.OrdinalIgnoreCase);

    private static void SetupWatcher(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return;

            var watcher = new FileSystemWatcher(path)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                EnableRaisingEvents = true
            };

            watcher.Created += (_, e) =>
            {
                if (!string.IsNullOrEmpty(e.FullPath) && !IsNoisyFolder(e.Name ?? ""))
                {
                    bool isDir = Directory.Exists(e.FullPath);
                    bool isApp = !isDir && (e.FullPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || e.FullPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase));

                    var item = new SearchResultItem(Path.GetFileName(e.FullPath), e.FullPath, isDir ? SearchItemKind.Folder : (isApp ? SearchItemKind.App : SearchItemKind.File));
                    if (isApp) AppIndex[e.FullPath] = item;
                    else FileIndex[e.FullPath] = item;
                }
            };

            watcher.Deleted += (_, e) =>
            {
                if (!string.IsNullOrEmpty(e.FullPath))
                {
                    AppIndex.TryRemove(e.FullPath, out SearchResultItem? _);
                    FileIndex.TryRemove(e.FullPath, out SearchResultItem? _);
                }
            };

            watcher.Renamed += (_, e) =>
            {
                if (!string.IsNullOrEmpty(e.OldFullPath))
                {
                    AppIndex.TryRemove(e.OldFullPath, out SearchResultItem? _);
                    FileIndex.TryRemove(e.OldFullPath, out SearchResultItem? _);
                }
                if (!string.IsNullOrEmpty(e.FullPath))
                {
                    bool isDir = Directory.Exists(e.FullPath);
                    bool isApp = !isDir && (e.FullPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || e.FullPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase));

                    var item = new SearchResultItem(Path.GetFileName(e.FullPath), e.FullPath, isDir ? SearchItemKind.Folder : (isApp ? SearchItemKind.App : SearchItemKind.File));
                    if (isApp) AppIndex[e.FullPath] = item;
                    else FileIndex[e.FullPath] = item;
                }
            };

            Watchers.Add(watcher);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Watcher-Fehler ({path}): {ex.Message}");
        }
    }

    public static List<SearchResultItem> Query(string query, CancellationToken token)
    {
        string cleanQuery = query.Trim();
        if (string.IsNullOrEmpty(cleanQuery)) return [];

        var results = new List<SearchResultItem>();

        // 1. QUICK-ACTION: Taschenrechner
        if (CalculatorEvaluator.TryEvaluate(cleanQuery, out string calcResult))
        {
            results.Add(new SearchResultItem($"= {calcResult}", calcResult, SearchItemKind.Calculator));
        }

        // 2. QUICK-ACTION: URL-Erkennung
        if (IsWebUrl(cleanQuery, out string fullUrl))
        {
            results.Add(new SearchResultItem($"Weblink öffnen: {cleanQuery}", fullUrl, SearchItemKind.Url));
        }

        // 3. QUICK-ACTION: System-Befehle
        CheckSystemActions(cleanQuery, results);

        string queryLower = cleanQuery.ToLowerInvariant();
        var matches = new List<(SearchResultItem Item, int Score)>();

        // 4. SMART SEARCH: Zuerst Apps durchsuchen
        ScoreCollection(AppIndex.Values, queryLower, matches, isAppCollection: true, token);

        // 5. SMART SEARCH: Dann Dateien & Ordner
        if (!token.IsCancellationRequested)
        {
            ScoreCollection(FileIndex.Values, queryLower, matches, isAppCollection: false, token);
        }

        // Sortieren nach Score & Frecency
        var rankedItems = matches
            .OrderByDescending(m => m.Score)
            .ThenBy(m => m.Item.Name.Length)
            .Select(m => m.Item)
            .Where(item => File.Exists(item.Path) || Directory.Exists(item.Path))
            .Take(25);

        results.AddRange(rankedItems);
        return results;
    }

    private static void ScoreCollection(
        IEnumerable<SearchResultItem> items,
        string queryLower,
        List<(SearchResultItem Item, int Score)> matches,
        bool isAppCollection,
        CancellationToken token)
    {
        foreach (var item in items)
        {
            if (token.IsCancellationRequested) break;

            int score = CalculateMatchScore(item, queryLower);

            if (score > 0)
            {
                if (isAppCollection) score += 25; // Apps bevorzugen
                score += FrecencyService.GetScoreBonus(item.Path); // Frecency-Bonus
                matches.Add((item, score));
            }
        }
    }

    private static int CalculateMatchScore(SearchResultItem item, string queryLower)
    {
        string nameLower = item.NameLower;
        string nameWithoutExt = item.NameWithoutExtLower;
        string acronym = item.Acronym;

        // 1. Exakter Match
        if (nameWithoutExt == queryLower || nameLower == queryLower)
        {
            return 120;
        }

        // 2. Exakter Akronym-Match (z. B. "vsc" für "Visual Studio Code")
        if (acronym.Length > 1 && acronym == queryLower)
        {
            return 110;
        }

        // 3. Beginnt mit Query
        if (nameWithoutExt.StartsWith(queryLower, StringComparison.Ordinal) ||
            nameLower.StartsWith(queryLower, StringComparison.Ordinal))
        {
            return 90;
        }

        // 4. Akronym beginnt mit Query
        if (acronym.Length > 1 && acronym.StartsWith(queryLower, StringComparison.Ordinal))
        {
            return 80;
        }

        // 5. Wortanfang innerhalb des Namens (z. B. "studio" in "Visual Studio")
        if (nameWithoutExt.Contains(" " + queryLower, StringComparison.Ordinal) ||
            nameWithoutExt.Contains("-" + queryLower, StringComparison.Ordinal) ||
            nameWithoutExt.Contains("_" + queryLower, StringComparison.Ordinal))
        {
            return 75;
        }

        // 6. Substring Match (Contains)
        if (nameWithoutExt.Contains(queryLower, StringComparison.Ordinal))
        {
            return 50;
        }

        // 7. Fuzzy Subsequence Match (z. B. "chroem" -> Buchstaben in Reihenfolge)
        if (queryLower.Length >= 3 && IsSubsequence(queryLower, nameWithoutExt))
        {
            return 30;
        }

        return 0;
    }

    private static bool IsSubsequence(string pattern, string target)
    {
        int p = 0;
        for (int t = 0; t < target.Length && p < pattern.Length; t++)
        {
            if (pattern[p] == target[t]) p++;
        }
        return p == pattern.Length;
    }

    private static bool IsWebUrl(string query, out string fullUrl)
    {
        fullUrl = string.Empty;
        if (query.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            query.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            fullUrl = query;
            return true;
        }

        if (query.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ||
            query.EndsWith(".com", StringComparison.OrdinalIgnoreCase) ||
            query.EndsWith(".de", StringComparison.OrdinalIgnoreCase) ||
            query.EndsWith(".org", StringComparison.OrdinalIgnoreCase) ||
            query.EndsWith(".net", StringComparison.OrdinalIgnoreCase) ||
            query.EndsWith(".io", StringComparison.OrdinalIgnoreCase) ||
            query.EndsWith(".dev", StringComparison.OrdinalIgnoreCase))
        {
            fullUrl = "https://" + query;
            return true;
        }

        return false;
    }

    private static void CheckSystemActions(string query, List<SearchResultItem> results)
    {
        string q = query.ToLowerInvariant();

        if (q is "lock" or "sperren")
        {
            results.Add(new SearchResultItem("Bildschirm sperren", "cmd:lock", SearchItemKind.System));
        }
        else if (q is "restart" or "neustarten" or "reboot")
        {
            results.Add(new SearchResultItem("Computer neu starten", "cmd:restart", SearchItemKind.System));
        }
        else if (q is "shutdown" or "herunterfahren" or "ausschalten")
        {
            results.Add(new SearchResultItem("Computer herunterfahren", "cmd:shutdown", SearchItemKind.System));
        }
        else if (q is "trash" or "papierkorb")
        {
            results.Add(new SearchResultItem("Papierkorb öffnen", "cmd:trash", SearchItemKind.System));
            results.Add(new SearchResultItem("Papierkorb leeren", "cmd:emptytrash", SearchItemKind.System));
        }
        else if (q is "taskmgr" or "taskmanager" or "prozesse")
        {
            results.Add(new SearchResultItem("Task-Manager öffnen", "cmd:taskmgr", SearchItemKind.System));
        }
    }

    public static void Dispose()
    {
        foreach (var watcher in Watchers)
        {
            watcher.Dispose();
        }
        Watchers.Clear();
    }
}
