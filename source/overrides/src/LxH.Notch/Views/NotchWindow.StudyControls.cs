using System.Windows;
using System.Windows.Controls;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private readonly StudyControlBridgeService _studyBridge = new();

    private async void StudyControl_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string action) return;

        StudyStatusText.Text = "Sending command to the running Study Mode…";
        try
        {
            var accepted = await _studyBridge.SendCommandAsync(_studyMode.RootDirectory, action);
            StudyStatusText.Text = accepted
                ? $"Study command accepted · {button.Content}"
                : "Study Mode bridge is not connected. Launch the updated bundled Study Mode first; an older existing installation may not have the Notch bridge yet.";
        }
        catch (Exception ex)
        {
            StudyStatusText.Text = "Study command failed: " + ex.Message;
        }
    }
}