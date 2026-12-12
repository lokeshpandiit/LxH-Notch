using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private readonly QuickLauncherService _quickLauncher = new();
    private readonly DailyProductivityService _productivity = new();
    private readonly BatteryAlertService _batteryAlerts = new();
    private NotificationCenterService _notificationCenter = null!;
    private readonly DispatcherTimer _notesAutoSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private readonly DispatcherTimer _screenTimeTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private ScreenTimeService? _screenTimeService;
    private DateTime _nextProductivityRefresh = DateTime.MinValue;
    private bool _notesReady;

    private void InitializeDashboardExtras()
    {
        _loadingSettings = true;
        BatteryAlertsCheck.IsChecked = _settings.BatteryAlertsEnabled;
        ScreenTimeTrackingCheck.IsChecked = _settings.ScreenTimeTracking;
        PinNotesCheck.IsChecked = _settings.NotesPinned;
        _loadingSettings = false;

        // Screen-time data is stored beside the app's other local preferences.
        // The tracker records process names and elapsed seconds only.
        var screenTimeDirectory = Path.GetDirectoryName(_storage.NotesPath);
        _screenTimeService = new ScreenTimeService(
            string.IsNullOrWhiteSpace(screenTimeDirectory) ? AppContext.BaseDirectory : screenTimeDirectory);
        _screenTimeTimer.Tick += (_, _) => CaptureAndRefreshScreenTime();
        ScreenTimeTrackingCheck.Checked += ScreenTimeTracking_Changed;
        ScreenTimeTrackingCheck.Unchecked += ScreenTimeTracking_Changed;
        ScreenTimeClearButton.Click += ScreenTimeClear_Click;
        if (_settings.ScreenTimeTracking) _screenTimeTimer.Start();
        UpdateScreenTimeDashboard();

        _notificationCenter = new NotificationCenterService(_storage.NotificationsPath);
        NotificationsList.ItemsSource = _notificationCenter.Entries;
        LauncherResults.ItemsSource = _quickLauncher.Search(string.Empty);

        _notesAutoSaveTimer.Tick += (_, _) =>
        {
            _notesAutoSaveTimer.Stop();
            SaveNotesNow();
        };
        _notesReady = true;
        UpdatePinnedNote();
        RefreshProductivityScore();
        InitializeAdvancedDashboard();
        InitializeAccessibilitySettings();
    }

    private void UpdateDashboardExtras()
    {
        if (_notificationCenter is null) return;

        if (_settings.BatteryAlertsEnabled && _stats.BatteryPercent >= 0)
            _batteryAlerts.Check(_stats.BatteryPercent, _stats.IsOnAcPower, _notificationCenter);

        if (DateTime.Now >= _nextProductivityRefresh)
        {
            _nextProductivityRefresh = DateTime.Now.AddSeconds(15);
            RefreshProductivityScore();
        }
    }

    private void RefreshProductivityScore()
    {
        var snapshot = _productivity.Read(_studyMode.RootDirectory, DateTime.Now);
        ProductivityScoreText.Text = snapshot.HasData ? $"{snapshot.Score}/100" : "—";
        ProductivityDetailText.Text = snapshot.Summary;
    }

    private void ScreenTimeTracking_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;

        _settings.ScreenTimeTracking = ScreenTimeTrackingCheck.IsChecked == true;
        try
        {
            _storage.Save(_settings);
            if (_settings.ScreenTimeTracking)
            {
                _screenTimeService?.CaptureForegroundApplication();
                _screenTimeTimer.Start();
                StatusText.Text = "Local screen-time tracking enabled";
            }
            else
            {
                _screenTimeTimer.Stop();
                _screenTimeService?.Flush();
                StatusText.Text = "Local screen-time tracking paused";
            }
            UpdateScreenTimeDashboard();
            RefreshRuntimePollingCadence();
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not update screen-time setting: " + ex.Message;
        }
    }

    private void ScreenTimeClear_Click(object sender, RoutedEventArgs e)
    {
        var choice = MessageBox.Show(
            "Delete the locally stored screen-time history from this PC?",
            "Clear screen-time history",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (choice != MessageBoxResult.Yes) return;

        try
        {
            _screenTimeService?.ClearHistory();
            UpdateScreenTimeDashboard();
            StatusText.Text = "Screen-time history cleared";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not clear screen-time history: " + ex.Message;
        }
    }

    private void CaptureAndRefreshScreenTime()
    {
        if (!_settings.ScreenTimeTracking || _screenTimeService is null) return;
        try
        {
            _screenTimeService.CaptureForegroundApplication();
            UpdateScreenTimeDashboard();
        }
        catch (Exception ex)
        {
            // Screen-time is optional; tracking errors must not interrupt the Notch.
            StatusText.Text = "Screen-time tracking paused after an error: " + ex.Message;
            _screenTimeTimer.Stop();
        }
    }

    private void UpdateScreenTimeDashboard()
    {
        if (HomeScreenTimeValue is null || HomeScreenTimeDetail is null) return;
        if (!_settings.ScreenTimeTracking || _screenTimeService is null)
        {
            HomeScreenTimeValue.Text = "Not enabled";
            HomeScreenTimeDetail.Text = "Turn on local tracking in Settings";
            return;
        }

        var summary = _screenTimeService.GetTodaySummary();
        var total = TimeSpan.FromSeconds(Math.Max(0, summary.TotalSeconds));
        HomeScreenTimeValue.Text = total.TotalHours >= 1
            ? $"{(int)total.TotalHours}h {total.Minutes:00}m"
            : $"{(int)total.TotalMinutes}m";
        if (summary.ApplicationCount == 0)
        {
            HomeScreenTimeDetail.Text = "Tracking locally · waiting for foreground app activity";
            return;
        }

        var top = TimeSpan.FromSeconds(Math.Max(0, summary.TopApplicationSeconds));
        var topText = top.TotalHours >= 1
            ? $"{(int)top.TotalHours}h {top.Minutes:00}m"
            : $"{(int)top.TotalMinutes}m";
        HomeScreenTimeDetail.Text = $"Top: {summary.TopApplication} · {topText} · {summary.ApplicationCount} apps";
    }

    private void UpdatePinnedNote()
    {
        if (PinnedNoteLabel is null || HomePinnedNote is null) return;
        var visible = _settings.NotesPinned && !string.IsNullOrWhiteSpace(NotesBox.Text);
        PinnedNoteLabel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        HomePinnedNote.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        var text = NotesBox.Text.Trim().Replace("\r", " ").Replace("\n", " ");
        HomePinnedNote.Text = text.Length > 140 ? text[..140] + "…" : text;
    }

    private void Notes_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_notesReady) return;
        _notesAutoSaveTimer.Stop();
        _notesAutoSaveTimer.Start();
        UpdatePinnedNote();
        StatusText.Text = "Notes changed · saving automatically";
    }

    private void SaveNotesNow()
    {
        try
        {
            AtomicFileStorage.WriteAllText(_storage.NotesPath, NotesBox.Text);
            UpdatePinnedNote();
            StatusText.Text = "Notes saved locally";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not save notes: " + ex.Message;
        }
    }

    private void NotesPin_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings) return;
        _settings.NotesPinned = PinNotesCheck.IsChecked == true;
        _storage.Save(_settings);
        UpdatePinnedNote();
    }

    private void QuickLauncherSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        LauncherResults.ItemsSource = _quickLauncher.Search(LauncherSearchBox.Text);
    }

    private void QuickLauncherSearch_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _quickLauncher.LaunchQuery(LauncherSearchBox.Text);
        e.Handled = true;
    }

    private void QuickLauncherOpen_Click(object sender, RoutedEventArgs e)
    {
        if (LauncherResults.SelectedItem is LauncherEntry entry)
            _quickLauncher.Launch(entry);
        else
            _quickLauncher.LaunchQuery(LauncherSearchBox.Text);
    }

    private void LauncherResult_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LauncherResults.SelectedItem is LauncherEntry entry) _quickLauncher.Launch(entry);
    }

    private void NotificationsClear_Click(object sender, RoutedEventArgs e)
    {
        _notificationCenter?.Clear();
        StatusText.Text = "LxH notification history cleared";
    }

    private void PrepareDashboardExtrasForClose()
    {
        _notesAutoSaveTimer.Stop();
        _screenTimeTimer.Stop();
        _screenTimeService?.Flush();
        if (_notesReady) SaveNotesNow();
    }
}