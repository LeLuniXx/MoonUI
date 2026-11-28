using System.Windows.Media;

namespace MoonUI;

public enum EventCategory
{
    Work,       // Pastel Orange
    Personal,   // Pastel Coral
    Health,     // Pastel Green
    Study,      // Pastel Blue
    Default     // Pastel Green
}

public sealed class CalendarEventDetail
{
    public string Title { get; init; } = string.Empty;
    public string TimeStr { get; init; } = string.Empty;
    public EventCategory Category { get; init; } = EventCategory.Default;
    public string Link { get; init; } = string.Empty;

    public SolidColorBrush CategoryBrush => Category switch
    {
        EventCategory.Work => WorkBrush,
        EventCategory.Personal => PersonalBrush,
        EventCategory.Health => HealthBrush,
        EventCategory.Study => StudyBrush,
        _ => DefaultBrush
    };

    public string CategoryLabel => Category switch
    {
        EventCategory.Work => "Arbeit",
        EventCategory.Personal => "Privat",
        EventCategory.Health => "Gesundheit",
        EventCategory.Study => "Fokus",
        _ => "Termin"
    };
    
    public static readonly SolidColorBrush WorkBrush = CreateFrozenBrush("#FFFAB162");      // Pastell Orange
    public static readonly SolidColorBrush PersonalBrush = CreateFrozenBrush("#FFFF7582");  // Pastell Rose / Koralle
    public static readonly SolidColorBrush HealthBrush = CreateFrozenBrush("#FF4EBA87");    // Pastell Grün
    public static readonly SolidColorBrush StudyBrush = CreateFrozenBrush("#FF8A9DF8");     // Pastell Blau / Lavendel
    public static readonly SolidColorBrush DefaultBrush = CreateFrozenBrush("#FF56C596");   // Pastell Mint

    public static readonly SolidColorBrush EmptyTileBrush = CreateFrozenBrush("#FF20222B"); // Dunkles Quadrat
    public static readonly SolidColorBrush EmptyTileBorder = CreateFrozenBrush("#FF2C2E3A");
    public static readonly SolidColorBrush DimmedTileBrush = CreateFrozenBrush("#FF161820");

    private static SolidColorBrush CreateFrozenBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
