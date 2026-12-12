using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private bool _accessibilitySettingsInitialized;

    private void InitializeAccessibilitySettings()
    {
        if (_accessibilitySettingsInitialized || BrowserAutoHideCheck?.Parent is not Panel panel) return;
        var index = panel.Children.IndexOf(BrowserAutoHideCheck);
        if (index < 0) return;
        _accessibilitySettingsInitialized = true;

        var content = new StackPanel();
        content.Children.Add(new TextBlock
        {
            Text = "ACCESSIBILITY & PERFORMANCE",
            Foreground = new SolidColorBrush(Color.FromRgb(168, 191, 255)),
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 7)
        });

        var reduceMotion = new CheckBox
        {
            Content = "Reduce motion · use instant Notch expand/collapse",
            Foreground = new SolidColorBrush(Color.FromRgb(232, 234, 240)),
            IsChecked = _settings.ReduceMotion,
            Margin = new Thickness(0, 2, 0, 7)
        };
        reduceMotion.Checked += ReduceMotion_Changed;
        reduceMotion.Unchecked += ReduceMotion_Changed;
        content.Children.Add(reduceMotion);
        content.Children.Add(new TextBlock
        {
            Text = "Smooth transitions remain the default. Reduced Motion disables only the expand/collapse animation.",
            Foreground = new SolidColorBrush(Color.FromRgb(133, 138, 153)),
            FontSize = 9,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });

        var row = new Grid { Margin = new Thickness(0, 2, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(new TextBlock
        {
            Text = "Performance profile",
            Foreground = new SolidColorBrush(Color.FromRgb(215, 217, 225)),
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 10
        });
        var profile = new ComboBox { Width = 135, MinHeight = 26, FontSize = 10 };
        profile.Items.Add("Balanced");
        profile.Items.Add("Low Resource");
        profile.SelectedItem = string.Equals(_settings.PerformanceMode, "Low Resource", StringComparison.OrdinalIgnoreCase)
            ? "Low Resource" : "Balanced";
        profile.SelectionChanged += PerformanceMode_Changed;
        Grid.SetColumn(profile, 1);
        row.Children.Add(profile);
        content.Children.Add(row);
        content.Children.Add(new TextBlock
        {
            Text = "Low Resource slows background polling, reduces visualizer refresh rate and coalesces monitor-layout changes. Opt-in screen-time tracking remains active.",
            Foreground = new SolidColorBrush(Color.FromRgb(133, 138, 153)),
            FontSize = 9,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        });

        var card = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(17, 21, 31)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(48, 58, 80)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9),
            Margin = new Thickness(0, 10, 0, 8),
            Child = content
        };
        panel.Children.Insert(index + 1, card);

        ClipboardTrackingCheck.Checked += (_, _) => RefreshRuntimePollingCadence();
        ClipboardTrackingCheck.Unchecked += (_, _) => RefreshRuntimePollingCadence();
        IsVisibleChanged += (_, _) => RefreshRuntimePollingCadence();
        RefreshRuntimePollingCadence();
    }

    private void ReduceMotion_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox checkBox) return;
        _settings.ReduceMotion = checkBox.IsChecked == true;
        try
        {
            _storage.Save(_settings);
            StatusText.Text = _settings.ReduceMotion
                ? "Reduced motion enabled · Notch transitions are instant"
                : "Reduced motion disabled · smooth Notch transitions restored";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not save accessibility setting: " + ex.Message;
        }
    }

    private void PerformanceMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox combo || combo.SelectedItem is not string selected) return;
        _settings.PerformanceMode = selected == "Low Resource" ? "Low Resource" : "Balanced";
        try
        {
            _storage.Save(_settings);
            RefreshRuntimePollingCadence();
            StatusText.Text = _settings.PerformanceMode == "Low Resource"
                ? "Low Resource mode enabled · background polling reduced"
                : "Balanced performance mode enabled";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not save performance setting: " + ex.Message;
        }
    }
}
