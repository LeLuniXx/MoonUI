using System.Windows.Media;

namespace MoonUI;

public sealed class CalendarEventItem
{
    public string Title { get; init; } = string.Empty;
    public string DateDisplay { get; init; } = string.Empty;
    public string TimeDisplay { get; init; } = string.Empty;
    public string Location { get; init; } = string.Empty;
    public string Link { get; init; } = string.Empty;
    public string AccentColorHex { get; init; } = "#FF3498DB";
    public bool IsEmpty { get; init; }

    public string LocationDisplay => string.IsNullOrWhiteSpace(Location) ? "Google Kalender" : Location;

    private SolidColorBrush? _accentBrush;
    public SolidColorBrush AccentBrush
    {
        get
        {
            if (_accentBrush == null)
            {
                try
                {
                    var col = (Color)ColorConverter.ConvertFromString(AccentColorHex);
                    _accentBrush = new SolidColorBrush(col);
                    _accentBrush.Freeze();
                }
                catch
                {
                    _accentBrush = Brushes.SteelBlue;
                }
            }
            return _accentBrush;
        }
    }
}
