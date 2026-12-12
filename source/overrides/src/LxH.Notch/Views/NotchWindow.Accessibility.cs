using System.Windows;
using System.Windows.Controls;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private void InitializeAccessibilitySettings()
    {
        if (BrowserAutoHideCheck?.Parent is not Panel panel) return;
        var index = panel.Children.IndexOf(BrowserAutoHideCheck);
        if (index < 0) return;

        var section = new StackPanel { Margin = new Thickness(0, 10, 0, 8) };
        section.Children.Add(new TextBlock
        {
            Text = "ACCESSIBILITY & MOTION",
            Foreground = System.Windows.Media.Brushes.LightSteelBlue,
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 5)
        });

        var reduceMotion = new CheckBox
        {
            Content = "Reduce motion · use instant Notch expand/collapse",
            Foreground = System.Windows.Media.Brushes.Gainsboro,
            IsChecked = _settings.ReduceMotion,
            Margin = new Thickness(0, 2, 0, 3)
        };
        reduceMotion.Checked += ReduceMotion_Changed;
        reduceMotion.Unchecked += ReduceMotion_Changed;
        section.Children.Add(reduceMotion);
        section.Children.Add(new TextBlock
        {
            Text = "When enabled, hover transitions do not animate. The Notch keeps the same saved position, size and controls.",
            Foreground = System.Windows.Media.Brushes.Gray,
            FontSize = 9,
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Insert(index + 1, section);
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
}
