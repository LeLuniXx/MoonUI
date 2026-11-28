namespace MoonUI;

public enum SpriteDisplayMode
{
    Disabled,
    FloatingWindow,
    InIsland
}

public sealed class UserSettings
{
    public double Opacity { get; set; } = 0.9;
    public double CornerRadius { get; set; } = 20;
    public string BgHex { get; set; } = "#FF111215";
    public string SettingsBgHex { get; set; } = "#FF181A19";
    public string BorderHex { get; set; } = "#33FFFFFF";
    public SpriteDisplayMode SpriteMode { get; set; } = SpriteDisplayMode.InIsland;
    public bool AutoCaptureClipboard { get; set; } = true;
    public double? SpriteLeft { get; set; }
    public double? SpriteTop { get; set; }
    public double IslandScale { get; set; } = 1.0;
    public bool EnableSnowOverlay { get; set; } = false;
}
