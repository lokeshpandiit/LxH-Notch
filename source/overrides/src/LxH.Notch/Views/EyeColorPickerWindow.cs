using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LxH.Notch.Views;

/// <summary>
/// A compact HSV colour picker with a full saturation/value spectrum,
/// rainbow hue strip, hexadecimal entry and a live preview.
/// </summary>
internal sealed class EyeColorPickerWindow : Window
{
    private readonly Grid _spectrum = new();
    private readonly Canvas _spectrumOverlay = new();
    private readonly Border _preview = new();
    private readonly TextBox _hexBox = new();
    private readonly Canvas _hueCanvas = new();
    private readonly Border _hueMarker = new();
    private readonly Ellipse _spectrumMarker = new();
    private double _hue;
    private double _saturation;
    private double _value;
    private bool _updating;

    public string SelectedColorHex => ToHex(CurrentColor);

    private Color CurrentColor => FromHsv(_hue, _saturation, _value);

    public EyeColorPickerWindow(string title, string initialColor)
    {
        Title = title;
        Width = 360;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = Brush("#10131B");
        Foreground = Brush("#F2F4F8");
        FontFamily = new FontFamily("Segoe UI");
        Padding = new Thickness(0);

        var initial = ParseColor(initialColor);
        ToHsv(initial, out _hue, out _saturation, out _value);
        BuildInterface();
        UpdatePickerVisuals();
    }

    private void BuildInterface()
    {
        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(new TextBlock
        {
            Text = "Choose any colour",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("#F2F4F8"),
            Margin = new Thickness(0, 0, 0, 12)
        });

        var spectrumBorder = new Border
        {
            CornerRadius = new CornerRadius(9),
            BorderBrush = Brush("#454B5B"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 0, 13)
        };
        _spectrum.Width = 320;
        _spectrum.Height = 170;
        _spectrum.ClipToBounds = true;
        _spectrum.Children.Add(new Border { Background = Brush("#FF0000") });
        _spectrum.Children.Add(new Border
        {
            Background = new LinearGradientBrush(
                Color.FromArgb(255, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255),
                new Point(0, 0), new Point(1, 0))
        });
        _spectrum.Children.Add(new Border
        {
            Background = new LinearGradientBrush(
                Color.FromArgb(0, 0, 0, 0),
                Color.FromArgb(255, 0, 0, 0),
                new Point(0, 0), new Point(0, 1))
        });
        _spectrumOverlay.Width = 320;
        _spectrumOverlay.Height = 170;
        _spectrumMarker.Width = 15;
        _spectrumMarker.Height = 15;
        _spectrumMarker.Stroke = Brushes.White;
        _spectrumMarker.StrokeThickness = 2;
        _spectrumMarker.Fill = Brushes.Transparent;
        _spectrumMarker.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Colors.Black, BlurRadius = 4, ShadowDepth = 0, Opacity = 0.8
        };
        _spectrumOverlay.Children.Add(_spectrumMarker);
        var spectrumLayer = new Grid();
        spectrumLayer.Children.Add(_spectrum);
        spectrumLayer.Children.Add(_spectrumOverlay);
        spectrumBorder.Child = spectrumLayer;
        _spectrumOverlay.MouseLeftButtonDown += Spectrum_MouseDown;
        _spectrumOverlay.MouseMove += Spectrum_MouseMove;
        _spectrumOverlay.MouseLeftButtonUp += Spectrum_MouseUp;
        root.Children.Add(spectrumBorder);

        root.Children.Add(new TextBlock
        {
            Text = "HUE · RAINBOW",
            FontSize = 9,
            FontWeight = FontWeights.Bold,
            Foreground = Brush("#A8BFFF"),
            Margin = new Thickness(0, 0, 0, 6)
        });

        _hueCanvas.Height = 22;
        _hueCanvas.Width = 320;
        _hueCanvas.Background = RainbowBrush();
        _hueMarker.Width = 4;
        _hueMarker.Height = 26;
        _hueMarker.Background = Brushes.White;
        _hueMarker.BorderBrush = Brush("#171A23");
        _hueMarker.BorderThickness = new Thickness(1);
        _hueCanvas.Children.Add(_hueMarker);
        _hueCanvas.MouseLeftButtonDown += Hue_MouseDown;
        _hueCanvas.MouseMove += Hue_MouseMove;
        _hueCanvas.MouseLeftButtonUp += Hue_MouseUp;
        root.Children.Add(_hueCanvas);

        var valueRow = new Grid { Margin = new Thickness(0, 15, 0, 0) };
        valueRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        valueRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });
        valueRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        valueRow.Children.Add(new TextBlock
        {
            Text = "HEX colour",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush("#C4CAD7")
        });
        _hexBox.Text = "#A8BFFF";
        _hexBox.Height = 32;
        _hexBox.Padding = new Thickness(8, 5, 8, 5);
        _hexBox.Background = Brush("#1B202C");
        _hexBox.Foreground = Brushes.White;
        _hexBox.BorderBrush = Brush("#454B5B");
        _hexBox.CaretBrush = Brushes.White;
        _hexBox.VerticalContentAlignment = VerticalAlignment.Center;
        _hexBox.TextChanged += HexBox_TextChanged;
        Grid.SetColumn(_hexBox, 1);
        valueRow.Children.Add(_hexBox);

        _preview.Width = 34;
        _preview.Height = 27;
        _preview.CornerRadius = new CornerRadius(6);
        _preview.BorderThickness = new Thickness(1);
        _preview.BorderBrush = Brush("#6B7280");
        _preview.HorizontalAlignment = HorizontalAlignment.Right;
        _preview.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_preview, 2);
        valueRow.Children.Add(_preview);
        root.Children.Add(valueRow);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0)
        };
        var cancel = MakeButton("Cancel", "#242A37");
        cancel.Click += (_, _) => { DialogResult = false; Close(); };
        var choose = MakeButton("Choose colour", "#526EAF");
        choose.Margin = new Thickness(8, 0, 0, 0);
        choose.Click += (_, _) =>
        {
            if (!TryApplyHexText()) return;
            DialogResult = true;
            Close();
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(choose);
        root.Children.Add(buttons);

        Content = new Border
        {
            Background = Brush("#10131B"),
            CornerRadius = new CornerRadius(14),
            BorderBrush = Brush("#303747"),
            BorderThickness = new Thickness(1),
            Child = root
        };
    }

    private static Button MakeButton(string text, string background) => new()
    {
        Content = text,
        Height = 34,
        MinWidth = 90,
        Padding = new Thickness(12, 4, 12, 4),
        Foreground = Brushes.White,
        Background = Brush(background),
        BorderBrush = Brush("#4A5366"),
        BorderThickness = new Thickness(1),
        Cursor = Cursors.Hand
    };

    private static SolidColorBrush Brush(string hex) =>
        new((Color)ColorConverter.ConvertFromString(hex));

    private static LinearGradientBrush RainbowBrush()
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        brush.GradientStops.Add(new GradientStop(Colors.Red, 0));
        brush.GradientStops.Add(new GradientStop(Colors.Magenta, 0.16));
        brush.GradientStops.Add(new GradientStop(Colors.Blue, 0.33));
        brush.GradientStops.Add(new GradientStop(Colors.Cyan, 0.5));
        brush.GradientStops.Add(new GradientStop(Colors.Lime, 0.66));
        brush.GradientStops.Add(new GradientStop(Colors.Yellow, 0.83));
        brush.GradientStops.Add(new GradientStop(Colors.Red, 1));
        return brush;
    }

    private void Hue_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _hueCanvas.CaptureMouse();
        SetHueFromPointer(e.GetPosition(_hueCanvas).X);
        e.Handled = true;
    }

    private void Hue_MouseMove(object sender, MouseEventArgs e)
    {
        if (_hueCanvas.IsMouseCaptured)
            SetHueFromPointer(e.GetPosition(_hueCanvas).X);
    }

    private void Hue_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_hueCanvas.IsMouseCaptured) _hueCanvas.ReleaseMouseCapture();
    }

    private void SetHueFromPointer(double x)
    {
        _hue = Math.Clamp(x / Math.Max(1, _hueCanvas.ActualWidth), 0, 1) * 360;
        UpdatePickerVisuals();
    }

    private void Spectrum_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _spectrumOverlay.CaptureMouse();
        SetSpectrumFromPointer(e.GetPosition(_spectrumOverlay));
        e.Handled = true;
    }

    private void Spectrum_MouseMove(object sender, MouseEventArgs e)
    {
        if (_spectrumOverlay.IsMouseCaptured)
            SetSpectrumFromPointer(e.GetPosition(_spectrumOverlay));
    }

    private void Spectrum_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_spectrumOverlay.IsMouseCaptured) _spectrumOverlay.ReleaseMouseCapture();
    }

    private void SetSpectrumFromPointer(Point point)
    {
        _saturation = Math.Clamp(point.X / Math.Max(1, _spectrumOverlay.ActualWidth), 0, 1);
        _value = 1 - Math.Clamp(point.Y / Math.Max(1, _spectrumOverlay.ActualHeight), 0, 1);
        UpdatePickerVisuals();
    }

    private void HexBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating || !TryParseHex(_hexBox.Text, out var color)) return;
        ToHsv(color, out _hue, out _saturation, out _value);
        UpdatePickerVisuals(updateHex: false);
    }

    private bool TryApplyHexText()
    {
        if (TryParseHex(_hexBox.Text, out var color))
        {
            ToHsv(color, out _hue, out _saturation, out _value);
            UpdatePickerVisuals();
            return true;
        }

        MessageBox.Show(this, "Enter a valid HEX colour such as #A8BFFF.", "Invalid colour",
            MessageBoxButton.OK, MessageBoxImage.Information);
        _hexBox.Focus();
        _hexBox.SelectAll();
        return false;
    }

    private void UpdatePickerVisuals(bool updateHex = true)
    {
        var pureHue = FromHsv(_hue, 1, 1);
        _spectrum.Children[0] = new Border { Background = new SolidColorBrush(pureHue) };
        Canvas.SetLeft(_spectrumMarker, Math.Clamp(_saturation * _spectrumOverlay.Width - 7.5, -1, _spectrumOverlay.Width - 14));
        Canvas.SetTop(_spectrumMarker, Math.Clamp((1 - _value) * _spectrumOverlay.Height - 7.5, -1, _spectrumOverlay.Height - 14));

        var color = CurrentColor;
        _preview.Background = new SolidColorBrush(color);
        _updating = true;
        if (updateHex) _hexBox.Text = ToHex(color);
        _hueMarker.Margin = new Thickness(0);
        Canvas.SetLeft(_hueMarker, Math.Clamp((_hue / 360) * _hueCanvas.Width - 2, 0, _hueCanvas.Width - 4));
        _updating = false;
    }

    private static Color ParseColor(string input)
    {
        try { return (Color)ColorConverter.ConvertFromString(input); }
        catch { return Color.FromRgb(168, 191, 255); }
    }

    private static bool TryParseHex(string? input, out Color color)
    {
        color = Colors.Transparent;
        if (string.IsNullOrWhiteSpace(input)) return false;
        try
        {
            var candidate = input.Trim();
            if (!candidate.StartsWith("#", StringComparison.Ordinal)) candidate = "#" + candidate;
            var parsed = ColorConverter.ConvertFromString(candidate);
            if (parsed is not Color value) return false;
            color = value;
            return true;
        }
        catch { return false; }
    }

    private static string ToHex(Color color) =>
        $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static void ToHsv(Color color, out double hue, out double saturation, out double value)
    {
        var r = color.R / 255d;
        var g = color.G / 255d;
        var b = color.B / 255d;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        hue = 0;

        if (delta > 0)
        {
            if (max == r) hue = 60 * (((g - b) / delta) % 6);
            else if (max == g) hue = 60 * (((b - r) / delta) + 2);
            else hue = 60 * (((r - g) / delta) + 4);
        }

        if (hue < 0) hue += 360;
        saturation = max <= 0 ? 0 : delta / max;
        value = max;
    }

    private static Color FromHsv(double hue, double saturation, double value)
    {
        hue = ((hue % 360) + 360) % 360;
        saturation = Math.Clamp(saturation, 0, 1);
        value = Math.Clamp(value, 0, 1);
        var chroma = value * saturation;
        var x = chroma * (1 - Math.Abs((hue / 60 % 2) - 1));
        var m = value - chroma;
        var (r, g, b) = hue switch
        {
            < 60 => (chroma, x, 0d),
            < 120 => (x, chroma, 0d),
            < 180 => (0d, chroma, x),
            < 240 => (0d, x, chroma),
            < 300 => (x, 0d, chroma),
            _ => (chroma, 0d, x)
        };
        return Color.FromRgb(
            (byte)Math.Round((r + m) * 255),
            (byte)Math.Round((g + m) * 255),
            (byte)Math.Round((b + m) * 255));
    }
}

internal static class EyeColorPickerParsing
{
    internal static string NormalizeColorHex(string? value, string fallback)
    {
        try
        {
            var candidate = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
            if (!candidate.StartsWith("#", StringComparison.Ordinal)) candidate = "#" + candidate;
            var parsed = ColorConverter.ConvertFromString(candidate);
            if (parsed is Color color) return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        }
        catch { }
        return fallback;
    }
}
