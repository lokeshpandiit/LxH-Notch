using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private readonly ScreenTimeService _screenTimeFeature = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LxH Notch"));
    private readonly DispatcherTimer _screenTimeFeatureTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private TrayIconService? _trayFeature;
    private bool _featuresInitializing = true;
    private bool _featuresAllowClose;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            _trayFeature = new TrayIconService(this, ShowFromTray, HideToTray, StartFocusFromTray, ExitFromTray);
            Closed += (_, _) =>
            {
                _screenTimeFeatureTimer.Stop();
                _browserAutoHideTimer.Stop();
                _screenTimeFeature.Flush();
                _trayFeature?.Dispose();
            };
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Tray icon unavailable · {ex.Message}";
        }
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        _featuresInitializing = true;
        ScreenTimeTrackingCheck.IsChecked = _settings.ScreenTimeTracking;
        ScreenTimeTrackingCheck.Checked += ScreenTimeTrackingChanged;
        ScreenTimeTrackingCheck.Unchecked += ScreenTimeTrackingChanged;
        ScreenTimeClearButton.Click += ScreenTimeClearClicked;
        _screenTimeFeatureTimer.Tick += (_, _) => CaptureScreenTimeFeature();
        _featuresInitializing = false;
        ConfigureScreenTimeFeature();
        ConfigureBrowserAutoHideFeature();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_featuresAllowClose && _trayFeature is not null)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private void ShowFromTray()
    {
        Show();
        PositionAtTopCenter();
        Activate();
    }

    private void HideToTray() => Hide();

    private void StartFocusFromTray()
    {
        ShowFromTray();
        if (!_focusRunning) FocusStart_Click(this, new RoutedEventArgs());
    }

    private void ExitFromTray()
    {
        _featuresAllowClose = true;
        Close();
    }

    private void ScreenTimeTrackingChanged(object sender, RoutedEventArgs e)
    {
        if (_featuresInitializing) return;
        _settings.ScreenTimeTracking = ScreenTimeTrackingCheck.IsChecked == true;
        _storage.Save(_settings);
        ConfigureScreenTimeFeature();
    }

    private void ConfigureScreenTimeFeature()
    {
        if (_settings.ScreenTimeTracking) _screenTimeFeatureTimer.Start();
        else
        {
            _screenTimeFeatureTimer.Stop();
            _screenTimeFeature.Flush();
        }
        UpdateScreenTimeFeatureDisplay();
    }

    private void CaptureScreenTimeFeature()
    {
        if (!_settings.ScreenTimeTracking) return;
        _screenTimeFeature.CaptureForegroundApplication();
        UpdateScreenTimeFeatureDisplay();
    }

    private void UpdateScreenTimeFeatureDisplay()
    {
        if (!_settings.ScreenTimeTracking)
        {
            HomeScreenTimeValue.Text = "Not enabled";
            HomeScreenTimeDetail.Text = "Turn on local tracking in Settings";
            return;
        }

        var summary = _screenTimeFeature.GetTodaySummary();
        HomeScreenTimeValue.Text = FormatScreenTime(summary.TotalSeconds);
        HomeScreenTimeDetail.Text = summary.TopApplication is null
            ? "No app usage recorded yet"
            : $"Top app · {summary.TopApplication} · {FormatScreenTime(summary.TopApplicationSeconds)}";
    }

    private static string FormatScreenTime(long seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return span.TotalHours >= 1 ? $"{(int)span.TotalHours}h {span.Minutes:00}m" : $"{span.TotalMinutes:0}m";
    }

    private void ScreenTimeClearClicked(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            "Clear all locally stored LxH Notch screen-time history? This does not affect Study Mode records.",
            "Clear screen-time history", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        _screenTimeFeature.ClearHistory();
        UpdateScreenTimeFeatureDisplay();
        StatusText.Text = "Local screen-time history cleared";
    }
}