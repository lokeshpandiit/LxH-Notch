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
    private DateTime _nextProductivityRefresh = DateTime.MinValue;
    private bool _notesReady;

    private void InitializeDashboardExtras()
    {
        _loadingSettings = true;
        BatteryAlertsCheck.IsChecked = _settings.BatteryAlertsEnabled;
        PinNotesCheck.IsChecked = _settings.NotesPinned;
        _loadingSettings = false;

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
            File.WriteAllText(_storage.NotesPath, NotesBox.Text);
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
        if (_notesReady) SaveNotesNow();
    }
}