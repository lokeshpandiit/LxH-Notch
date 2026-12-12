using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private readonly Stopwatch _toolStopwatch = new();
    private readonly DispatcherTimer _timerToolsTick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private TimeSpan _countdownRemaining = TimeSpan.FromMinutes(25);
    private DateTimeOffset _countdownEnd;
    private bool _countdownRunning;

    private void InitializeTimerTools()
    {
        StopwatchValueText.Text = "00:00:00";
        _countdownRemaining = TimeSpan.FromMinutes(25);
        UpdateCountdownDisplay();
        _timerToolsTick.Tick += (_, _) => RefreshTimerTools();
        Closed += (_, _) => _timerToolsTick.Stop();
    }

    private void RefreshTimerTools()
    {
        StopwatchValueText.Text = FormatTimerValue(_toolStopwatch.Elapsed);

        if (!_countdownRunning) return;
        _countdownRemaining = _countdownEnd - DateTimeOffset.Now;
        if (_countdownRemaining <= TimeSpan.Zero)
        {
            _countdownRemaining = TimeSpan.Zero;
            _countdownRunning = false;
            _timerToolsTick.Stop();
            CountdownToggleButton.Content = "Start";
            TimerStatusText.Text = "Countdown finished";
            _notificationCenter?.Add("Timer complete", "Your LxH countdown has finished.", "Info");
        }
        UpdateCountdownDisplay();
    }

    private static string FormatTimerValue(TimeSpan value)
    {
        if (value < TimeSpan.Zero) value = TimeSpan.Zero;
        return value.TotalHours >= 1
            ? $"{(int)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}"
            : $"{(int)value.TotalMinutes:00}:{value.Seconds:00}";
    }

    private void UpdateCountdownDisplay() =>
        CountdownValueText.Text = FormatTimerValue(_countdownRemaining);

    private void StopwatchToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_toolStopwatch.IsRunning)
        {
            _toolStopwatch.Stop();
            StopwatchToggleButton.Content = "Resume";
            TimerStatusText.Text = "Stopwatch paused";
        }
        else
        {
            _toolStopwatch.Start();
            _timerToolsTick.Start();
            StopwatchToggleButton.Content = "Pause";
            TimerStatusText.Text = "Stopwatch running";
        }
        RefreshTimerTools();
    }

    private void StopwatchReset_Click(object sender, RoutedEventArgs e)
    {
        _toolStopwatch.Reset();
        StopwatchValueText.Text = "00:00:00";
        StopwatchToggleButton.Content = "Start";
        TimerStatusText.Text = "Stopwatch reset";
    }

    private void CountdownToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_countdownRunning)
        {
            _countdownRemaining = _countdownEnd - DateTimeOffset.Now;
            if (_countdownRemaining < TimeSpan.Zero) _countdownRemaining = TimeSpan.Zero;
            _countdownRunning = false;
            CountdownToggleButton.Content = "Resume";
            TimerStatusText.Text = "Countdown paused";
        }
        else
        {
            if (_countdownRemaining <= TimeSpan.Zero)
                _countdownRemaining = GetCountdownDurationFromInput();

            if (_countdownRemaining <= TimeSpan.Zero) return;
            _countdownEnd = DateTimeOffset.Now.Add(_countdownRemaining);
            _countdownRunning = true;
            CountdownToggleButton.Content = "Pause";
            TimerStatusText.Text = "Countdown running";
            _timerToolsTick.Start();
        }
        UpdateCountdownDisplay();
    }

    private void CountdownReset_Click(object sender, RoutedEventArgs e)
    {
        _countdownRunning = false;
        _timerToolsTick.Stop();
        _countdownRemaining = GetCountdownDurationFromInput();
        CountdownToggleButton.Content = "Start";
        UpdateCountdownDisplay();
        TimerStatusText.Text = "Countdown reset";
    }

    private TimeSpan GetCountdownDurationFromInput()
    {
        if (!int.TryParse(CountdownMinutesBox.Text, out var minutes) || minutes is < 1 or > 720)
        {
            TimerStatusText.Text = "Enter a duration between 1 and 720 minutes";
            return TimeSpan.Zero;
        }
        return TimeSpan.FromMinutes(minutes);
    }
}
