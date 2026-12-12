using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private readonly StudyControlBridgeService _studyBridge = new();
    private readonly DispatcherTimer _studyStatusTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly CancellationTokenSource _studyBridgeLifetime = new();
    private bool _studyStatusPollingStarted;
    private bool _studyStatusPollInFlight;
    private bool _studyBridgeDisposed;
    private bool _studyCloseHandlerRegistered;
    private bool _studyBridgeWasConnected;

    private void StartStudyStatusPolling()
    {
        if (_studyStatusPollingStarted || _studyBridgeDisposed) return;
        if (!_studyCloseHandlerRegistered)
        {
            Closed += (_, _) => DisposeStudyBridge();
            _studyCloseHandlerRegistered = true;
        }
        _studyStatusPollingStarted = true;
        _studyStatusTimer.Tick += StudyStatusTimer_Tick;
        _studyStatusTimer.Start();
        BuildStudySettingsControls();
        _ = RefreshStudySettingsAsync();
        _ = RefreshStudyStatusAsync();
        RefreshRuntimePollingCadence();
    }

    private void StopStudyStatusPolling()
    {
        _studyStatusTimer.Stop();
        _studyStatusTimer.Tick -= StudyStatusTimer_Tick;
        _studyStatusPollingStarted = false;
    }

    private void DisposeStudyBridge()
    {
        if (_studyBridgeDisposed) return;
        _studyBridgeDisposed = true;
        StopStudyStatusPolling();
        _studyBridgeLifetime.Cancel();
        _studyBridgeLifetime.Dispose();
    }

    private async void StudyStatusTimer_Tick(object? sender, EventArgs e) =>
        await RefreshStudyStatusAsync();

    private async Task RefreshStudyStatusAsync()
    {
        if (_studyStatusPollInFlight || _studyBridgeDisposed) return;
        _studyStatusPollInFlight = true;
        try
        {
            var status = await _studyBridge.GetStatusAsync(_studyMode.RootDirectory, _studyBridgeLifetime.Token);
            if (_studyBridgeDisposed) return;

            if (status is null)
            {
                _studyBridgeWasConnected = false;
                StudyLivePhaseText.Text = "STUDY ENGINE NOT CONNECTED";
                StudyLiveRemainingText.Text = "--:--:--";
                StudyStatusText.Text = "Live controls unavailable · Open Study Mode to reconnect";
                return;
            }

            StudyLivePhaseText.Text = status.Phase.ToUpperInvariant();
            var remaining = Math.Max(0, status.RemainingSeconds);
            StudyLiveRemainingText.Text = $"{remaining / 3600:00}:{remaining % 3600 / 60:00}:{remaining % 60:00}";

            var flags = new List<string>();
            if (status.IsBreak) flags.Add("Break");
            if (status.QuickStudyActive) flags.Add("Quick Study");
            if (status.ManualPause) flags.Add("Paused");
            if (status.ParentBreakLeft > 0)
                flags.Add($"Parent break {status.ParentBreakLeft / 60:00}:{status.ParentBreakLeft % 60:00}");
            var detail = flags.Count == 0 ? "Running" : string.Join(" · ", flags);
            StudyStatusText.Text = $"Connected · Study day {status.StudyDay} · {detail}";

            var justConnected = !_studyBridgeWasConnected;
            _studyBridgeWasConnected = true;
            var lowResource = string.Equals(_settings.PerformanceMode, "Low Resource", StringComparison.OrdinalIgnoreCase);
            var settingsSyncInterval = lowResource ? TimeSpan.FromMinutes(2) : TimeSpan.FromSeconds(30);
            var settingsSyncDue = justConnected || DateTime.UtcNow - _lastStudySettingsSyncAt >= settingsSyncInterval;
            if (StudyPage.IsVisible && settingsSyncDue && !_studySettingsDirty && !_studySettingsRefreshInFlight)
                _ = RefreshStudySettingsAsync();
        }
        catch (OperationCanceledException) when (_studyBridgeLifetime.IsCancellationRequested)
        {
            // Expected when the Notch closes.
        }
        catch (Exception ex)
        {
            if (_studyBridgeDisposed) return;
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
        if (_studyBridgeDisposed || sender is not Button button || button.Tag is not string action) return;

        button.IsEnabled = false;
        StudyStatusText.Text = "Sending command to the running Study Mode…";
        try
        {
            var accepted = await _studyBridge.SendCommandAsync(_studyMode.RootDirectory, action, _studyBridgeLifetime.Token);
            if (_studyBridgeDisposed) return;

            StudyStatusText.Text = accepted
                ? $"Study command accepted · {button.Content}"
                : "Study Mode is not connected or did not accept the command. Open Study Mode and try again.";
            _ = RefreshStudyStatusAsync();
        }
        catch (OperationCanceledException) when (_studyBridgeLifetime.IsCancellationRequested)
        {
            // Expected when the Notch closes.
        }
        catch (Exception ex)
        {
            if (!_studyBridgeDisposed) StudyStatusText.Text = "Study command failed: " + ex.Message;
        }
        finally
        {
            if (!_studyBridgeDisposed) button.IsEnabled = true;
        }
    }
}
