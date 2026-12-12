namespace LxH.Notch.Models;

public sealed class AppSettings
{
    public string Theme { get; set; } = "Pure Black";
    public bool EyesEnabled { get; set; } = true;
    public string EyeShape { get; set; } = "Vertical";
    public string EyeColor { get; set; } = "Theme";
    public string CustomEyeColor { get; set; } = "#A8BFFF";
    public string CustomEyeGlowColor { get; set; } = "#A8BFFF";
    public double EyeSize { get; set; } = 14;
    public double EyeSpacing { get; set; } = 13;
    public double EyeGlow { get; set; } = 12;
    public double BlinkIntervalSeconds { get; set; } = 4.5;
    public bool EyeTracking { get; set; } = true;
    public bool ClipboardTracking { get; set; } = false;
    public bool ScreenTimeTracking { get; set; } = false;
    public bool BrowserAutoHide { get; set; } = true;
    public int FocusMinutes { get; set; } = 25;

    public double NotchWidth { get; set; } = 220;
    public double NotchHeight { get; set; } = 38;
    public string NotchBrandName { get; set; } = "LxH";
    public bool ShowClock { get; set; }
    public bool AlwaysShowMusicIndicator { get; set; }
    public bool MusicReactiveEyesEnabled { get; set; } = true;
    public bool MusicDanceModeEnabled { get; set; }
    public bool HasSavedNotchPosition { get; set; }
    public double NotchLeft { get; set; }
    public double NotchTop { get; set; }

    public bool BatteryAlertsEnabled { get; set; } = true;
    public bool NotesPinned { get; set; }
    public string WeatherLocation { get; set; } = string.Empty;
    public bool MediaVisualizerEnabled { get; set; }
}