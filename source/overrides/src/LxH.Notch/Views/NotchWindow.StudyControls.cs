using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private readonly StudyControlBridgeService _studyBridge = new();
    private readonly DispatcherTimer _studyStatusTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _studyStatusPollingStarted;
    private bool _studyStatusPollInFlight;

    private void StartStudyStatusPolling()
    {
        if (_studyStatusPollingStarted) return;
        _studyStatusPollingStarted = true;
        _studyStatusTimer.Tick += StudyStatusTimer_Tick;
        _studyStatusTimer.Start();
        _ = RefreshStudyStatusAsync();
    }

    private void StopStudyStatusPolling()
    {
        _studyStatusTimer.Stop();
        _studyStatusTimer.Tick -= StudyStatusTimer_Tick;
        _studyStatusPollingStarted = false;
    }

    private async void StudyStatusTimer_Tick(object? sender, EventArgs e) =>
        await RefreshStudyStatusAsync();

    private async Task RefreshStudyStatusAsync()
    {
        if (_studyStatusPollInFlight) return;
        _studyStatusPollInFlight = true;
        try
        {
            var status = await _studyBridge.GetStatusAsync(_studyMode.RootDirectory);
            if (status is null)
            {
                StudyLivePhaseText.Text = "STUDY ENGINE NOT CONNECTED";
                StudyLiveRemainingText.Text = "--:--:--";
                return;
            }

            StudyLivePhaseText.Text = status.Phase.ToUpperInvariant();
            var remaining = Math.Max(0, status.RemainingSeconds);
            StudyLiveRemainingText.Text = $"{remaining / 3600:00}:{remaining % 3600 / 60:00}:{remaining % 60:00}";
            StudyStatusText.Text = $"Live · Study day {status.StudyDay}";
        }
        catch (Exception ex)
        {
            StudyLivePhaseText.Text = "STUDY STATUS UNAVAILABLE";
            StudyLiveRemainingText.Text = "--:--:--";
            StudyStatusText.Text = "Status sync: " + ex.Message;
        }
        finally
        {
            _studyStatusPollInFlight = false;
        }
    }

    private async void StudyControl_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string action) return;

        StudyStatusText.Text = "Sending command to the running Study Mode…";
        try
        {
            var accepted = await _studyBridge.SendCommandAsync(_studyMode.RootDirectory, action);
            StudyStatusText.Text = accepted
                ? $"Study command accepted · {button.Content}"
                : "Study Mode bridge is not connected. The updated engine needs one launch to activate live controls.";
            _ = RefreshStudyStatusAsync();
        }
        catch (Exception ex)
        {
            StudyStatusText.Text = "Study command failed: " + ex.Message;
        }
    }
}