using System.Windows;
using System.Windows.Controls;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private void PickEyeColor_Click(object sender, RoutedEventArgs e)
    {
        var initial = _settings.EyeColor == "Custom"
            ? _settings.CustomEyeColor
            : CurrentPresetEyeColor();
        var picker = new EyeColorPickerWindow("Choose Eye Colour", initial) { Owner = this };
        if (picker.ShowDialog() != true) return;

        _loadingSettings = true;
        _settings.CustomEyeColor = picker.SelectedColorHex;
        SelectCombo(EyeColorCombo, "Custom");
        _loadingSettings = false;
        SaveSettingsFromUi();
    }

    private void PickEyeGlowColor_Click(object sender, RoutedEventArgs e)
    {
        var picker = new EyeColorPickerWindow("Choose Eye Glow / Side Colour", _settings.CustomEyeGlowColor)
        {
            Owner = this
        };
        if (picker.ShowDialog() != true) return;

        _settings.CustomEyeGlowColor = picker.SelectedColorHex;
        SaveSettingsFromUi();
    }

    private string CurrentPresetEyeColor()
    {
        var themeColor = _settings.Theme switch
        {
            "Ember Dark" => "#FF9B65",
            "Ocean Blue" => "#63C9FF",
            "Silver Light" => "#C6CBD8",
            _ => "#A8BFFF"
        };

        return _settings.EyeColor switch
        {
            "White" => "#FFFFFF",
            "Cyan" => "#63E6FF",
            "Violet" => "#B69AFF",
            "Orange" => "#FF9B65",
            "Green" => "#7EE0B5",
            _ => themeColor
        };
    }
}
