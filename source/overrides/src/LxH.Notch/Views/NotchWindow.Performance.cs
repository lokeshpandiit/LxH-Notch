using System;
using System.Windows;
using System.Windows.Threading;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private void RefreshRuntimePollingCadence()
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;

        var visible = IsVisible;
        var expanded = _expanded;
        var low = string.Equals(_settings.PerformanceMode, "Low Resource", StringComparison.OrdinalIgnoreCase);
        _audioSpectrum?.SetLowResourceMode(low);

        TimeSpan Interval(double balancedSeconds, double lowSeconds) =>
            TimeSpan.FromSeconds(low ? lowSeconds : balancedSeconds);

        if (!visible)
        {
            _clockTimer.Interval = Interval(30, 60);
            _statsTimer.Interval = Interval(20, 30);
            _mediaRefreshTimer.Interval = Interval(30, 45);
            _studyStatusTimer.Interval = Interval(15, 30);
            _advancedMetricsTimer.Interval = Interval(30, 60);
            _screenTimeTimer.Interval = Interval(15, 30);
            _musicUiTimer.Interval = TimeSpan.FromMilliseconds(low ? 100 : 66);
            _clipboardTimer.Interval = Interval(3, 5);
        }
        else if (expanded)
        {
            _clockTimer.Interval = TimeSpan.FromSeconds(1);
            _statsTimer.Interval = Interval(2, 5);
            _mediaRefreshTimer.Interval = Interval(3, 10);
            _studyStatusTimer.Interval = Interval(1, 3);
            _advancedMetricsTimer.Interval = Interval(5, 15);
            _screenTimeTimer.Interval = Interval(5, 15);
            _musicUiTimer.Interval = TimeSpan.FromMilliseconds(low ? 80 : 33);
            _clipboardTimer.Interval = Interval(0.9, 2);
        }
        else
        {
            _clockTimer.Interval = TimeSpan.FromSeconds(1);
            _statsTimer.Interval = Interval(5, 15);
            _mediaRefreshTimer.Interval = Interval(10, 20);
            _studyStatusTimer.Interval = Interval(5, 10);
            _advancedMetricsTimer.Interval = Interval(15, 30);
            _screenTimeTimer.Interval = Interval(10, 20);
            _musicUiTimer.Interval = TimeSpan.FromMilliseconds(low ? 80 : 50);
            _clipboardTimer.Interval = Interval(1.5, 3);
        }

        // Screen-time capture is opt-in too; keep its sampler on the selected cadence.
        if (_settings.ScreenTimeTracking)
        {
            if (!_screenTimeTimer.IsEnabled) _screenTimeTimer.Start();
        }
        else
        {
            _screenTimeTimer.Stop();
        }

        // Clipboard capture is explicitly opt-in. Do not spend periodic wakeups
        // checking the clipboard while the feature is disabled.
        if (_settings.ClipboardTracking)
        {
            if (!_clipboardTimer.IsEnabled) _clipboardTimer.Start();
        }
        else
        {
            _clipboardTimer.Stop();
        }
    }
}
