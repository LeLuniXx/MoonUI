using System;
using System.IO;
using System.Text;
using System.Windows.Media;
using MoonUI.Services;

namespace MoonUI;

public enum SearchItemKind
{
    File,
    Folder,
    App,
    Calendar,
    Calculator,
    Url,
    System
}

public sealed class SearchResultItem
{
    public string Name { get; }
    public string Path { get; }
    public SearchItemKind Kind { get; }
    public ImageSource? CustomIcon { get; init; }
    public Action? CustomAction { get; init; }

    public string NameLower { get; }
    public string NameWithoutExtLower { get; }
    public string Acronym { get; }

    public SearchResultItem(string name, string path, SearchItemKind kind = SearchItemKind.File)
    {
        Name = name;
        Path = path;
        Kind = kind;

        NameLower = name.ToLowerInvariant();
        string withoutExt = System.IO.Path.GetFileNameWithoutExtension(name);
        NameWithoutExtLower = string.IsNullOrEmpty(withoutExt) ? NameLower : withoutExt.ToLowerInvariant();
        Acronym = BuildAcronym(withoutExt.Length > 0 ? withoutExt : name);
    }

    public string TypeLabel => Kind switch
    {
        SearchItemKind.App => "App",
        SearchItemKind.Folder => "Ordner",
        SearchItemKind.Calendar => "Termin",
        SearchItemKind.Calculator => "Rechner",
        SearchItemKind.Url => "Web",
        SearchItemKind.System => "Befehl",
        _ => "Datei"
    };

    private ImageSource? _icon;
    public ImageSource? Icon => CustomIcon ?? (_icon ??= WindowsIconService.GetIcon(Path, Kind));

    private static string BuildAcronym(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        var sb = new StringBuilder();
        bool nextIsInitial = true;

        foreach (char c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                if (nextIsInitial)
                {
                    sb.Append(char.ToLowerInvariant(c));
                    nextIsInitial = false;
                }
            }
            else
            {
                nextIsInitial = true;
            }
        }

        return sb.ToString();
    }
}
