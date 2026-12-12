using System.Windows;
using System.Windows.Controls;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private void InitializeClipboardControls()
    {
        ClipboardTrackingCheck.Checked += (_, _) => UpdateClipboardCaptureStatus();
        ClipboardTrackingCheck.Unchecked += (_, _) => UpdateClipboardCaptureStatus();
        UpdateClipboardCaptureStatus();
    }

    private void ClipboardCaptureToggle_Click(object sender, RoutedEventArgs e)
    {
        ClipboardTrackingCheck.IsChecked = !_settings.ClipboardTracking;
        UpdateClipboardCaptureStatus();
        StatusText.Text = _settings.ClipboardTracking
            ? "Clipboard capture enabled · new items stay on this PC."
            : "Clipboard capture paused · saved history is kept.";
    }

    private void UpdateClipboardCaptureStatus()
    {
        var enabled = _settings.ClipboardTracking;
        ClipboardCaptureToggleButton.Content = enabled ? "Pause capture" : "Enable capture";
        ClipboardCaptureStatusText.Text = enabled
            ? "Capture is ON · recent text, links and copied images are saved locally."
            : "Capture is OFF · turn it on to collect new clipboard items. Existing history is preserved.";
    }
}
