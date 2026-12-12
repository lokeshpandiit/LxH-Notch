namespace LxH.Notch.Models;
public sealed class NotchSettings
{
 public string Theme { get; set; } = "Pure Black";
 public string AccentHex { get; set; } = "#B9D9FF";
 public bool EyesEnabled { get; set; } = true;
 public bool EyeGlow { get; set; } = true;
 public bool EyeGaze { get; set; } = true;
 public double EyeWidth { get; set; } = 5;
 public double EyeHeight { get; set; } = 14;
 public double EyeSpacing { get; set; } = 10;
 public double BlinkSeconds { get; set; } = 4.2;
 public bool ClipboardCaptureEnabled { get; set; } = true;
 public int ClipboardLimit { get; set; } = 50;
}
