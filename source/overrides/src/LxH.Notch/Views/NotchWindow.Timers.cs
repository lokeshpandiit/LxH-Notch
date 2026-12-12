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
    private bool _pomodoroRunning;
    private bool _pomodoroStudyPhase = true;
    private TimeSpan _pomodoroRemaining = TimeSpan.FromMinutes(25);
    private DateTimeOffset _pomodoroEnd;
    private int _pomodoroCompletedCycles;

    private void InitializeTimerTools()
    {
        StopwatchValueText.Text = "00:00:00";
        _countdownRemaining = TimeSpan.FromMinutes(25);
        UpdateCountdownDisplay();
        UpdatePomodoroDisplay();
        _timerToolsTick.Tick += (_, _) => RefreshTimerTools();
        Closed += (_, _) => _timerToolsTick.Stop();
    }

    private void RefreshTimerTools()
    {
        StopwatchValueText.Text = FormatTimerValue(_toolStopwatch.Elapsed);

        if (_countdownRunning)
        {
            _countdownRemaining = _countdownEnd - DateTimeOffset.Now;
            if (_countdownRemaining <= TimeSpan.Zero)
            {
                _countdownRemaining = TimeSpan.Zero;
                _countdownRunning = false;
                CountdownToggleButton.Content = "Start";
                TimerStatusText.Text = "Countdown finished";
                _notificationCenter?.Add("Timer complete", "Your LxH countdown has finished.", "Info");
            }
            UpdateCountdownDisplay();
        }

        if (_pomodoroRunning)
        {
            _pomodoroRemaining = _pomodoroEnd - DateTimeOffset.Now;
            if (_pomodoroRemaining <= TimeSpan.Zero)
            {
                var completedPhase = _pomodoroStudyPhase ? "Study session" : "Break";
                _notificationCenter?.Add("Pomodoro complete", completedPhase + " finished.", "Reminder");
                _pomodoroStudyPhase = !_pomodoroStudyPhase;
                if (_pomodoroStudyPhase) _pomodoroCompletedCycles++;
                _pomodoroRemaining = TimeSpan.FromMinutes(_pomodoroStudyPhase ? 25 : 5);
                _pomodoroEnd = DateTimeOffset.Now.Add(_pomodoroRemaining);
            }
            UpdatePomodoroDisplay();
        }

        UpdateTimerTickState();
    }

    private void UpdateTimerTickState()
    {
        if (_toolStopwatch.IsRunning || _countdownRunning || _pomodoroRunning)
            _timerToolsTick.Start();
        else
            _timerToolsTick.Stop();
    }

    private void UpdatePomodoroDisplay()
    {
        if (PomodoroValueText is null || PomodoroPhaseText is null) return;
        PomodoroValueText.Text = FormatTimerValue(_pomodoroRemaining);
        PomodoroPhaseText.Text = _pomodoroStudyPhase ? "FOCUS · CYCLE " + (_pomodoroCompletedCycles + 1).ToString() : "SHORT BREAK";
        PomodoroToggleButton.Content = _pomodoroRunning ? "Pause" : (_pomodoroRemaining < TimeSpan.FromMinutes(_pomodoroStudyPhase ? 25 : 5) ? "Resume" : "Start");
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
        UpdateTimerTickState();
        RefreshTimerTools();
    }

    private void StopwatchReset_Click(object sender, RoutedEventArgs e)
    {
        _toolStopwatch.Reset();
        StopwatchValueText.Text = "00:00:00";
        StopwatchToggleButton.Content = "Start";
        TimerStatusText.Text = "Stopwatch reset";
        UpdateTimerTickState();
    }

    private void PomodoroToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_pomodoroRunning)
        {
            _pomodoroRemaining = _pomodoroEnd - DateTimeOffset.Now;
            if (_pomodoroRemaining < TimeSpan.Zero) _pomodoroRemaining = TimeSpan.Zero;
            _pomodoroRunning = false;
            UpdateTimerTickState();
            TimerStatusText.Text = "Pomodoro paused";
            UpdatePomodoroDisplay();
            return;
        }

        if (_pomodoroRemaining <= TimeSpan.Zero)
        {
            _pomodoroStudyPhase = true;
            _pomodoroRemaining = TimeSpan.FromMinutes(25);
        }
        _pomodoroRunning = true;
        _pomodoroEnd = DateTimeOffset.Now.Add(_pomodoroRemaining);
        _timerToolsTick.Start();
        TimerStatusText.Text = "Pomodoro running · focus and short-break cycle";
        UpdatePomodoroDisplay();
    }

    private void PomodoroStop_Click(object sender, RoutedEventArgs e)
    {
        _pomodoroRunning = false;
        _pomodoroStudyPhase = true;
        _pomodoroRemaining = TimeSpan.FromMinutes(25);
        UpdateTimerTickState();
        TimerStatusText.Text = "Pomodoro stopped";
        UpdatePomodoroDisplay();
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
        UpdateTimerTickState();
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
