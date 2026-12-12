using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.IO;
using LxH.Notch.Models;
using Microsoft.Win32;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private readonly SystemDetailService _systemDetailService = new();
    private readonly DispatcherTimer _advancedMetricsTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private TextBlock? _diskDetailsText;
    private TextBlock? _networkDetailsText;
    private StackPanel? _screenTimeAppsPanel;
    private StackPanel? _screenTimeDaysPanel;
    private ComboBox? _screenTimeRangeCombo;
    private readonly CalendarIcsSyncService _calendarIcsService = new();
    private TextBox? _calendarFeedUrlBox;
    private CancellationTokenSource? _calendarSyncCancellation;
    private TextBlock? _weatherForecastText;

    private void InitializeAdvancedDashboard()
    {
        if (NetworkText?.Parent is Panel homePanel && homePanel.Children.IndexOf(NetworkText) is var networkIndex && networkIndex >= 0)
        {
            var metrics = new StackPanel { Margin = new Thickness(0, 5, 0, 0) };
            metrics.Children.Add(new TextBlock
            {
                Text = "STORAGE & NETWORK DETAIL",
                Foreground = System.Windows.Media.Brushes.LightSteelBlue,
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 5, 0, 3)
            });
            _diskDetailsText = new TextBlock
            {
                Text = "Disk usage · reading drives…",
                Foreground = System.Windows.Media.Brushes.Gainsboro,
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 2)
            };
            _networkDetailsText = new TextBlock
            {
                Text = "Network · measuring throughput…",
                Foreground = System.Windows.Media.Brushes.Gainsboro,
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 2)
            };
            metrics.Children.Add(_diskDetailsText);
            metrics.Children.Add(_networkDetailsText);
            homePanel.Children.Insert(networkIndex + 1, metrics);
        }

        if (ScreenTimeClearButton?.Parent is Panel settingsPanel)
        {
            var index = settingsPanel.Children.IndexOf(ScreenTimeClearButton);
            if (index >= 0)
            {
                var block = new StackPanel { Margin = new Thickness(0, 8, 0, 6) };
                block.Children.Add(new TextBlock
                {
                    Text = "SCREEN-TIME ANALYTICS",
                    Foreground = System.Windows.Media.Brushes.LightSteelBlue,
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 0, 0, 6)
                });

                var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
                controls.Children.Add(new TextBlock
                {
                    Text = "Range",
                    Foreground = System.Windows.Media.Brushes.Gainsboro,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0)
                });
                _screenTimeRangeCombo = new ComboBox { Width = 105, MinHeight = 26, SelectedIndex = 1 };
                _screenTimeRangeCombo.Items.Add(new ComboBoxItem { Content = "Today", Tag = 1 });
                _screenTimeRangeCombo.Items.Add(new ComboBoxItem { Content = "7 days", Tag = 7 });
                _screenTimeRangeCombo.Items.Add(new ComboBoxItem { Content = "30 days", Tag = 30 });
                _screenTimeRangeCombo.SelectionChanged += (_, _) => RefreshScreenTimeAnalytics();
                controls.Children.Add(_screenTimeRangeCombo);
                var export = new Button { Content = "Export CSV", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(8, 3, 8, 3) };
                export.Click += ScreenTimeAnalyticsExport_Click;
                controls.Children.Add(export);
                block.Children.Add(controls);

                block.Children.Add(new TextBlock
                {
                    Text = "TOP APPS",
                    Foreground = System.Windows.Media.Brushes.LightSteelBlue,
                    FontSize = 9,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 4, 0, 4)
                });
                _screenTimeAppsPanel = new StackPanel();
                block.Children.Add(_screenTimeAppsPanel);
                block.Children.Add(new TextBlock
                {
                    Text = "DAILY USAGE",
                    Foreground = System.Windows.Media.Brushes.LightSteelBlue,
                    FontSize = 9,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 9, 0, 4)
                });
                _screenTimeDaysPanel = new StackPanel();
                block.Children.Add(_screenTimeDaysPanel);
                settingsPanel.Children.Insert(index + 1, block);
            }
        }

        _advancedMetricsTimer.Tick += (_, _) =>
        {
            RefreshAdvancedSystemMetrics();
            RefreshScreenTimeAnalytics();
        };
        _advancedMetricsTimer.Start();
        Closed += (_, _) =>
        {
            _advancedMetricsTimer.Stop();
            _calendarSyncCancellation?.Cancel();
        };
        RefreshAdvancedSystemMetrics();
        RefreshScreenTimeAnalytics();
    }

    private void RefreshAdvancedSystemMetrics()
    {
        try
        {
            var snapshot = _systemDetailService.Capture();
            if (_diskDetailsText is not null)
            {
                _diskDetailsText.Text = snapshot.Drives.Count == 0
                    ? "Disk usage · no ready local drives"
                    : "Disk · " + string.Join("   ", snapshot.Drives.Select(drive =>
                        $"{drive.Name} {SystemDetailService.FormatBytes(drive.TotalBytes - drive.FreeBytes)} used / {SystemDetailService.FormatBytes(drive.TotalBytes)}"));
            }

            if (_networkDetailsText is not null)
            {
                var net = snapshot.Network;
                _networkDetailsText.Text =
                    $"Live · ↓ {SystemDetailService.FormatRate(net.DownloadBytesPerSecond)}   ↑ {SystemDetailService.FormatRate(net.UploadBytesPerSecond)}\n"
                    + $"Session totals · ↓ {SystemDetailService.FormatBytes(net.TotalReceivedBytes)}   ↑ {SystemDetailService.FormatBytes(net.TotalSentBytes)}";
            }
        }
        catch (Exception ex)
        {
            if (_diskDetailsText is not null) _diskDetailsText.Text = "System detail unavailable · " + ex.Message;
        }
    }

    private void RefreshScreenTimeAnalytics()
    {
        if (_screenTimeAppsPanel is null || _screenTimeDaysPanel is null || _screenTimeService is null) return;
        var days = (_screenTimeRangeCombo?.SelectedItem as ComboBoxItem)?.Tag is int selected ? selected : 7;
        var data = _screenTimeService.GetAnalytics(days);
        _screenTimeAppsPanel.Children.Clear();
        _screenTimeDaysPanel.Children.Clear();

        if (!_settings.ScreenTimeTracking && data.TotalSeconds <= 0)
        {
            _screenTimeAppsPanel.Children.Add(CreateAnalyticsLabel("Local tracking is off. Enable it to start collecting process-name usage."));
            return;
        }

        if (!_settings.ScreenTimeTracking)
            _screenTimeAppsPanel.Children.Add(CreateAnalyticsLabel("Tracking is paused · showing previously saved local history."));

        if (data.TotalSeconds <= 0)
        {
            _screenTimeAppsPanel.Children.Add(CreateAnalyticsLabel("No foreground app usage recorded in this range."));
        }
        else
        {
            var max = Math.Max(1, data.Applications.Take(6).Max(item => item.TotalSeconds));
            foreach (var app in data.Applications.Take(6))
            {
                var row = new StackPanel { Margin = new Thickness(0, 2, 0, 4) };
                row.Children.Add(CreateAnalyticsLabel($"{app.Application} · {FormatScreenTime(app.TotalSeconds)}"));
                row.Children.Add(new ProgressBar
                {
                    Minimum = 0,
                    Maximum = max,
                    Value = Math.Clamp(app.TotalSeconds, 0, max),
                    Height = 5,
                    Margin = new Thickness(0, 2, 0, 0)
                });
                _screenTimeAppsPanel.Children.Add(row);
            }
        }

        var maxDay = Math.Max(1, data.DailyUsage.Max(item => item.TotalSeconds));
        foreach (var day in data.DailyUsage)
        {
            var row = new StackPanel { Margin = new Thickness(0, 2, 0, 3) };
            row.Children.Add(CreateAnalyticsLabel($"{day.Date:ddd dd MMM} · {FormatScreenTime(day.TotalSeconds)}"));
            row.Children.Add(new ProgressBar
            {
                Minimum = 0,
                Maximum = maxDay,
                Value = Math.Clamp(day.TotalSeconds, 0, maxDay),
                Height = 4,
                Margin = new Thickness(0, 2, 0, 0)
            });
            _screenTimeDaysPanel.Children.Add(row);
        }
    }

    private static TextBlock CreateAnalyticsLabel(string text) => new()
    {
        Text = text,
        Foreground = System.Windows.Media.Brushes.Gainsboro,
        FontSize = 9,
        TextWrapping = TextWrapping.Wrap
    };

    private void ScreenTimeAnalyticsExport_Click(object sender, RoutedEventArgs e)
    {
        if (_screenTimeService is null) return;
        var days = (_screenTimeRangeCombo?.SelectedItem as ComboBoxItem)?.Tag is int selected ? selected : 7;
        var dialog = new SaveFileDialog
        {
            Title = "Export local screen-time report",
            Filter = "CSV spreadsheet (*.csv)|*.csv",
            FileName = $"LxH-Screen-Time-{DateTime.Today:yyyy-MM-dd}-{days}days.csv",
            AddExtension = true,
            DefaultExt = ".csv"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _screenTimeService.Flush();
            _screenTimeService.ExportCsv(dialog.FileName, days);
            StatusText.Text = $"Screen-time CSV exported · {dialog.FileName}";
        }
        catch (Exception ex) { StatusText.Text = "Could not export screen-time report: " + ex.Message; }
    }

    private void InitializeCalendarSyncUi()
    {
        if (CalendarEventsList.Parent is not Panel calendarPanel) return;
        var index = calendarPanel.Children.IndexOf(CalendarEventsList);
        if (index < 0) return;

        var sync = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
        sync.Children.Add(new TextBlock
        {
            Text = "CALENDAR SYNC · iCalendar (.ics)",
            Foreground = System.Windows.Media.Brushes.LightSteelBlue,
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 5)
        });
        _calendarFeedUrlBox = new TextBox
        {
            MinWidth = 260,
            Height = 28,
            ToolTip = "Read-only public HTTPS or HTTP .ics feed URL",
            Margin = new Thickness(0, 0, 0, 5)
        };
        sync.Children.Add(_calendarFeedUrlBox);
        var buttons = new WrapPanel();
        var syncButton = new Button { Content = "Sync feed", Margin = new Thickness(0, 0, 6, 0) };
        syncButton.Click += CalendarSyncFeed_Click;
        var importButton = new Button { Content = "Import .ics", Margin = new Thickness(0, 0, 6, 0) };
        importButton.Click += CalendarImportFile_Click;
        var exportButton = new Button { Content = "Export .ics" };
        exportButton.Click += CalendarExportFile_Click;
        buttons.Children.Add(syncButton);
        buttons.Children.Add(importButton);
        buttons.Children.Add(exportButton);
        sync.Children.Add(buttons);
        sync.Children.Add(new TextBlock
        {
            Text = "Feeds are read-only and refresh only when you press Sync. Local events remain separate. Common daily, weekly, monthly and yearly recurrence rules expand into individual entries (up to 100 per event); advanced RRULE patterns are not expanded. LxH never uploads your calendar.",
            Foreground = System.Windows.Media.Brushes.Gray,
            FontSize = 9,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 0, 0)
        });
        calendarPanel.Children.Insert(index, sync);
    }

    private async void CalendarSyncFeed_Click(object sender, RoutedEventArgs e)
    {
        var url = _calendarFeedUrlBox?.Text.Trim() ?? string.Empty;
        if (url.Length == 0)
        {
            CalendarStatusText.Text = "Paste a public iCalendar feed URL first.";
            return;
        }
        _calendarSyncCancellation?.Cancel();
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        _calendarSyncCancellation = request;
        try
        {
            CalendarStatusText.Text = "Downloading calendar feed…";
            var imported = await _calendarIcsService.DownloadAsync(url, request.Token);
            if (_calendarWindowClosed) return;
            var safeSource = new UriBuilder(new Uri(url)) { UserName = string.Empty, Password = string.Empty, Query = string.Empty, Fragment = string.Empty };
            var sourceKey = safeSource.Uri.AbsoluteUri;
            var count = _calendarService?.ReplaceExternalSource(sourceKey, imported) ?? 0;
            CalendarStatusText.Text = $"Calendar feed synced · {count} events updated. Manual events were kept.";
        }
        catch (OperationCanceledException) { if (!_calendarWindowClosed) CalendarStatusText.Text = "Calendar sync cancelled."; }
        catch (Exception ex) { if (!_calendarWindowClosed) CalendarStatusText.Text = "Calendar sync failed · " + ex.Message; }
        finally
        {
            if (ReferenceEquals(_calendarSyncCancellation, request)) _calendarSyncCancellation = null;
        }
    }

    private void CalendarImportFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Import calendar file", Filter = "iCalendar (*.ics)|*.ics|All files (*.*)|*.*", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var imported = _calendarIcsService.ImportFile(dialog.FileName);
            var sourceKey = "file:" + Path.GetFullPath(dialog.FileName);
            var count = _calendarService?.ReplaceExternalSource(sourceKey, imported) ?? 0;
            CalendarStatusText.Text = $"Imported {count} events from {Path.GetFileName(dialog.FileName)}.";
        }
        catch (Exception ex) { CalendarStatusText.Text = "Could not import calendar · " + ex.Message; }
    }

    private void CalendarExportFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export LxH calendar",
            Filter = "iCalendar (*.ics)|*.ics",
            FileName = $"LxH-Calendar-{DateTime.Today:yyyy-MM-dd}.ics",
            AddExtension = true,
            DefaultExt = ".ics"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _calendarIcsService.ExportFile(dialog.FileName, _calendarService is null ? Enumerable.Empty<CalendarEventItem>() : _calendarService.Events);
            CalendarStatusText.Text = $"Calendar exported · {dialog.FileName}";
        }
        catch (Exception ex) { CalendarStatusText.Text = "Could not export calendar · " + ex.Message; }
    }

    private void InitializeWeatherForecastUi()
    {
        if (WeatherStatusText.Parent is not Panel weatherPanel) return;
        var index = weatherPanel.Children.IndexOf(WeatherStatusText);
        if (index < 0) return;
        weatherPanel.Children.Insert(index + 1, new TextBlock
        {
            Text = "7-DAY FORECAST",
            Foreground = System.Windows.Media.Brushes.LightSteelBlue,
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 12, 0, 5)
        });
        _weatherForecastText = new TextBlock
        {
            Text = "Forecast appears after the first successful weather refresh.",
            Foreground = System.Windows.Media.Brushes.Gainsboro,
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };
        weatherPanel.Children.Insert(index + 2, _weatherForecastText);
    }

    private void UpdateWeatherForecast(IReadOnlyList<WeatherForecastDay> forecast)
    {
        if (_weatherForecastText is null) return;
        _weatherForecastText.Text = forecast.Count == 0
            ? "Forecast is not available for this location."
            : string.Join(Environment.NewLine, forecast.Select(day =>
                $"{day.Date:ddd dd MMM} · {day.Condition} · {day.LowC:0}° / {day.HighC:0}°"
                + (day.PrecipitationProbability is int rain ? $" · Rain {rain}%" : string.Empty)));
    }

    private static string FormatScreenTime(long seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return span.TotalHours >= 1 ? $"{(int)span.TotalHours}h {span.Minutes:00}m" : $"{span.TotalMinutes:0}m";
    }
}
