using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private static readonly Brush LightPrimary = FrozenBrush("#202638");
    private static readonly Brush LightSecondary = FrozenBrush("#687287");
    private static readonly Brush LightAccent = FrozenBrush("#526EAF");
    private static readonly Brush LightSurface = FrozenBrush("#FFFFFF");
    private static readonly Brush LightSurfaceAlt = FrozenBrush("#EDF1F7");
    private static readonly Brush LightBorder = FrozenBrush("#D6DDE9");
    private static readonly Brush DarkPrimary = FrozenBrush("#F3F4F8");
    private static readonly Brush DarkSecondary = FrozenBrush("#9296A5");
    private static readonly Brush DarkAccent = FrozenBrush("#A8BFFF");
    private static readonly Brush DarkSurface = FrozenBrush("#171922");
    private static readonly Brush DarkSurfaceAlt = FrozenBrush("#11131A");
    private static readonly Brush DarkBorder = FrozenBrush("#2B2E3A");

    private static Brush FrozenBrush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// Applies a complete light/dark palette to the expanded hub while keeping
    /// the compact Mac-like pill dark so the notch remains visually distinct.
    /// </summary>
    private void ApplyAppTheme()
    {
        if (Shell is null || ExpandedView is null) return;

        var light = string.Equals(_settings.Theme, "Silver Light", StringComparison.OrdinalIgnoreCase);
        Shell.Background = !light
            ? FrozenBrush("#07080C")
            : (_expanded ? FrozenBrush("#F4F6FB") : FrozenBrush("#07080C"));
        var paletteBorder = _settings.Theme switch
        {
            "Ember Dark" => FrozenBrush("#493025"),
            "Ocean Blue" => FrozenBrush("#243D52"),
            "Silver Light" => FrozenBrush("#3A3D48"),
            _ => DarkBorder
        };
        Shell.BorderBrush = light && _expanded ? LightBorder : paletteBorder;

        ApplyThemeToVisual(ExpandedView, light);
    }

    private static void ApplyThemeToVisual(DependencyObject root, bool light)
    {
        var primary = light ? LightPrimary : DarkPrimary;
        var secondary = light ? LightSecondary : DarkSecondary;
        var accent = light ? LightAccent : DarkAccent;
        var surface = light ? LightSurface : DarkSurface;
        var surfaceAlt = light ? LightSurfaceAlt : DarkSurfaceAlt;
        var borderBrush = light ? LightBorder : DarkBorder;

        if (root is TextBlock text)
        {
            var current = (text.Foreground as SolidColorBrush)?.Color;
            if (current.HasValue)
            {
                var hex = current.Value.ToString();
                if (string.Equals(hex, "#FFA8BFFF", StringComparison.OrdinalIgnoreCase))
                    text.Foreground = accent;
                else if (IsSecondaryText(hex))
                    text.Foreground = secondary;
                else if (IsPrimaryText(hex) || light)
                    text.Foreground = primary;
            }
        }
        else if (root is Button button)
        {
            button.Foreground = primary;
            button.Background = light ? surfaceAlt : FrozenBrush("#20232E");
            button.BorderBrush = borderBrush;
        }
        else if (root is TextBoxBase textBox)
        {
            textBox.Foreground = primary;
            textBox.Background = surface;
            textBox.BorderBrush = borderBrush;
        }
        else if (root is ComboBox combo)
        {
            combo.Foreground = primary;
            combo.Background = surface;
            combo.BorderBrush = borderBrush;
        }
        else if (root is ListBox listBox)
        {
            listBox.Foreground = primary;
            listBox.Background = surface;
            listBox.BorderBrush = borderBrush;
        }
        else if (root is Control control)
        {
            // Keep non-container controls readable in both palettes. Do not
            // overwrite their backgrounds, since sliders and pickers use
            // template-specific track/surface brushes.
            control.Foreground = primary;
            control.BorderBrush = borderBrush;
        }
        else if (root is Border border)
        {
            // Colour swatches are user-selected values, not theme surfaces.
            // Never recolour them when switching between dark and light modes.
            if (border.Name is "EyeColorSwatch" or "EyeGlowColorSwatch")
                return;

            var currentBackground = (border.Background as SolidColorBrush)?.Color.ToString();
            if (currentBackground is "#FF171922" or "#FF11131A" or "#FF101B28" or "#FF20232E")
                border.Background = light ? surface : (currentBackground == "#FF101B28" ? FrozenBrush("#101B28") : surface);
            var currentBorder = (border.BorderBrush as SolidColorBrush)?.Color.ToString();
            if (currentBorder is "#FF2B2E3A" or "#FF20364D" or "#FF292C37")
                border.BorderBrush = borderBrush;
        }

        var children = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < children; i++)
            ApplyThemeToVisual(VisualTreeHelper.GetChild(root, i), light);

        // Non-visual content (e.g. inline text in a ContentControl) is reached
        // through the visual tree once WPF has realized its template.
        if (root is FrameworkElement element && element.ContextMenu is not null)
            ApplyThemeToVisual(element.ContextMenu, light);
    }

    private static bool IsPrimaryText(string color) =>
        color is "#FFF5F6FA" or "#FFF3F4F8" or "#FFF4F5F8" or "#FFE8EAF0"
            or "#FFD5D7E0" or "#FFD7D9E1" or "#FFC9CAD3" or "#FFFFFFFF"
            or "#FFD3D6E0";

    private static bool IsSecondaryText(string color) =>
        color is "#FF9296A5" or "#FF858A99" or "#FF858A9A" or "#FFA4A8B5"
            or "#FFA7AAB6" or "#FF686E7D" or "#FF707584" or "#FF8F94A4";
}
