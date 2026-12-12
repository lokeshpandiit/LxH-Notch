using System.Windows;
using System.Windows.Input;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private void InitializeNotchCustomization()
    {
        _loadingSettings = true;
        NotchWidthSlider.Value = Math.Clamp(_settings.NotchWidth, NotchWidthSlider.Minimum, NotchWidthSlider.Maximum);
        NotchHeightSlider.Value = Math.Clamp(_settings.NotchHeight, NotchHeightSlider.Minimum, NotchHeightSlider.Maximum);
        NotchNameBox.Text = _settings.NotchBrandName;
        ShowClockCheck.IsChecked = _settings.ShowClock;
        AlwaysShowMusicIndicatorCheck.IsChecked = _settings.AlwaysShowMusicIndicator;
        MusicReactiveEyesCheck.IsChecked = _settings.MusicReactiveEyesEnabled;
        MusicDanceModeCheck.IsChecked = _settings.MusicDanceModeEnabled;
        NotchBrandText.Text = _settings.NotchBrandName;
        Width = _settings.NotchWidth;
        Height = _settings.NotchHeight;
        _loadingSettings = false;
        ApplyClockVisibility();
        UpdateCompactRightInfoVisibility();
        Shell.CornerRadius = new CornerRadius(Math.Min(Height / 2, 30));
    }

    private void NotchCustomization_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        ApplyNotchCustomizationFromUi();
        _storage.Save(_settings);
    }

    private void NotchCustomization_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingSettings) return;
        ApplyNotchCustomizationFromUi();
        _storage.Save(_settings);
    }

    private void ApplyNotchCustomizationFromUi()
    {
        var previousConfiguredWidth = _settings.NotchWidth;
        _settings.NotchWidth = Math.Clamp(NotchWidthSlider.Value, 150, 420);
        _settings.NotchHeight = Math.Clamp(NotchHeightSlider.Value, 28, 70);
        _settings.NotchBrandName = NormalizeBrandName(NotchNameBox.Text);
        _settings.ShowClock = ShowClockCheck.IsChecked == true;
        _settings.AlwaysShowMusicIndicator = AlwaysShowMusicIndicatorCheck.IsChecked == true;
        _settings.MusicReactiveEyesEnabled = MusicReactiveEyesCheck.IsChecked == true;
        _settings.MusicDanceModeEnabled = MusicDanceModeCheck.IsChecked == true;
        NotchBrandText.Text = _settings.NotchBrandName;

        if (!_expanded)
        {
            // Resize around the existing centre so dragging the width slider
            // does not make the compact Notch drift left or right.
            var centerX = Left + (Width / 2);
            var virtualLeft = SystemParameters.VirtualScreenLeft;
            var virtualTop = SystemParameters.VirtualScreenTop;
            var virtualWidth = Math.Max(1, SystemParameters.VirtualScreenWidth);
            var virtualHeight = Math.Max(1, SystemParameters.VirtualScreenHeight);

            // Keep the user's preferred dimensions in settings, but never let
            // the actual WPF surface exceed the current virtual desktop.
            Width = Math.Min(_settings.NotchWidth, virtualWidth);
            Height = Math.Min(_settings.NotchHeight, virtualHeight);
            Left = Math.Clamp(centerX - (Width / 2), virtualLeft, virtualLeft + virtualWidth - Width);
            Top = Math.Clamp(Top, virtualTop, virtualTop + virtualHeight - Height);

            if (_settings.HasSavedNotchPosition)
                _settings.NotchLeft = Left + (Width - _settings.NotchWidth) / 2;
        }
        else if (_settings.HasSavedNotchPosition)
        {
            // While expanded, keep the saved compact pill centre anchored to
            // the title-bar centre as its future compact width changes.
            _settings.NotchLeft -= (_settings.NotchWidth - previousConfiguredWidth) / 2;
        }

        Shell.CornerRadius = new CornerRadius(Math.Min((_expanded ? 54 : Height) / 2, 30));
        ApplyClockVisibility();
        UpdateCompactRightInfoVisibility();
        UpdateAudioCaptureState();
    }

    private void NotchName_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_loadingSettings) return;
        _settings.NotchBrandName = NormalizeBrandName(NotchNameBox.Text);
        NotchBrandText.Text = _settings.NotchBrandName;
        _storage.Save(_settings);
    }

    private static string NormalizeBrandName(string? value)
    {
        var cleaned = string.IsNullOrWhiteSpace(value) ? "LxH" : value.Trim();
        return cleaned.Length > 18 ? cleaned[..18] : cleaned;
    }

    private void ApplyClockVisibility()
    {
        var visibility = _settings.ShowClock ? Visibility.Visible : Visibility.Collapsed;
        ClockText.Visibility = _settings.ShowClock && !(_settings.AlwaysShowMusicIndicator && _isMusicPlaying)
            ? Visibility.Visible : Visibility.Collapsed;
        ExpandedClock.Visibility = visibility;
    }

    private void NotchDragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        e.Handled = true;
        try
        {
            DragMove();
            SaveCurrentNotchPosition();
        }
        catch { /* A lost mouse capture should not interrupt the Notch. */ }
    }

    private void SaveCurrentNotchPosition()
    {
        _settings.NotchLeft = Left + (Width - _settings.NotchWidth) / 2;
        _settings.NotchTop = Top;
        _settings.HasSavedNotchPosition = true;
        _storage.Save(_settings);
    }

    private void SetPositionAsDefault_Click(object sender, RoutedEventArgs e)
    {
        SaveCurrentNotchPosition();
        StatusText.Text = "Current Notch position saved as default";
    }

    private void ResetNotchPosition_Click(object sender, RoutedEventArgs e)
    {
        _settings.HasSavedNotchPosition = false;
        PositionAtTopCenter();
        _storage.Save(_settings);
        StatusText.Text = "Notch position restored to top-centre";
    }
}