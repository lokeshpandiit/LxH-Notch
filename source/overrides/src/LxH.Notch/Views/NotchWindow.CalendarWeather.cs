using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using LxH.Notch.Models;
using LxH.Notch.Services;

namespace LxH.Notch.Views;

public partial class NotchWindow
{
    private CalendarReminderService? _calendarService;
    private readonly DispatcherTimer _calendarReminderTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly DispatcherTimer _weatherRefreshTimer = new() { Interval = TimeSpan.FromMinutes(30) };
    private readonly OpenMeteoWeatherService _weatherService = new();
    private CancellationTokenSource? _weatherRequestCancellation;
    private bool _weatherRequestRunning;
    private bool _calendarWindowClosed;

    private void InitializeCalendar()
    {
        _calendarService = new CalendarReminderService(_storage);
        CalendarEventsList.ItemsSource = _calendarService.Events;
        InitializeCalendarSyncUi();
        CalendarDatePicker.SelectedDate = DateTime.Today;
        CalendarTimeBox.Text = DateTime.Now.AddHours(1).ToString("HH:mm", CultureInfo.InvariantCulture);
        _calendarReminderTimer.Tick += (_, _) => CheckCalendarReminders();
        _calendarReminderTimer.Start();

        Closed += (_, _) =>
        {
            _calendarWindowClosed = true;
            _calendarReminderTimer.Stop();
            _weatherRefreshTimer.Stop();
            _weatherRequestCancellation?.Cancel();
            _calendarSyncCancellation?.Cancel();
        };
        CheckCalendarReminders();
    }

    private void AddCalendarEvent_Click(object sender, RoutedEventArgs e)
    {
        var title = CalendarTitleBox.Text.Trim();
        if (title.Length == 0)
        {
            CalendarStatusText.Text = "Enter an event title first.";
            return;
        }

        if (CalendarDatePicker.SelectedDate is not DateTime date)
        {
            CalendarStatusText.Text = "Choose an event date.";
            return;
        }

        if (!TimeOnly.TryParseExact(CalendarTimeBox.Text.Trim(), "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var time))
        {
            CalendarStatusText.Text = "Enter the time in 24-hour HH:mm format.";
            return;
        }

        var startAt = date.Date.Add(time.ToTimeSpan());
        try
        {
            _calendarService?.Add(title, startAt, CalendarNotesBox.Text);
            CalendarTitleBox.Clear();
            CalendarNotesBox.Clear();
            CalendarStatusText.Text = "Event saved on this PC.";
            CheckCalendarReminders();
        }
        catch (Exception ex)
        {
            CalendarStatusText.Text = "Could not save event: " + ex.Message;
        }
    }

    private void RemoveCalendarEvent_Click(object sender, RoutedEventArgs e)
    {
        if (CalendarEventsList.SelectedItem is not CalendarEventItem selected)
        {
            CalendarStatusText.Text = "Select an event to remove.";
            return;
        }

        try
        {
            _calendarService?.Remove(selected.Id);
            CalendarStatusText.Text = "Event removed.";
        }
        catch (Exception ex)
        {
            CalendarStatusText.Text = "Could not remove event: " + ex.Message;
        }
    }

    private void CheckCalendarReminders()
    {
        if (_calendarService is null) return;
        try
        {
            foreach (var item in _calendarService.TakeDueReminders(DateTime.Now))
            {
                var message = $"Scheduled for {item.StartAt:HH:mm} · {item.StartAt:dd MMM}";
                _notificationCenter?.Add("Calendar reminder · " + item.Title, message, "Reminder");
                CalendarStatusText.Text = "Reminder added to Notification Center: " + item.Title;
            }
        }
        catch (Exception ex)
        {
            CalendarStatusText.Text = "Calendar reminder error: " + ex.Message;
        }
    }

    private void InitializeWeatherSettings()
    {
        WeatherLocationBox.Text = _settings.WeatherLocation;
        WeatherStatusText.Text = string.IsNullOrWhiteSpace(_settings.WeatherLocation)
            ? "Enter a city to see current weather. Internet is required."
            : "Weather is ready to refresh.";
        InitializeWeatherForecastUi();
        _weatherRefreshTimer.Tick += async (_, _) => await RefreshWeatherAsync(false);
        if (!string.IsNullOrWhiteSpace(_settings.WeatherLocation))
            _ = RefreshWeatherAsync(false);
    }

    private async void RefreshWeather_Click(object sender, RoutedEventArgs e) =>
        await RefreshWeatherAsync(true);

    private async Task RefreshWeatherAsync(bool saveLocation)
    {
        if (_weatherRequestRunning) return;
        var location = WeatherLocationBox.Text.Trim();
        if (location.Length < 2)
        {
            WeatherStatusText.Text = "Enter a city or town name.";
            return;
        }

        _weatherRequestRunning = true;
        WeatherRefreshButton.IsEnabled = false;
        WeatherStatusText.Text = "Getting current weather…";
        CancellationTokenSource? requestCancellation = null;
        try
        {
            requestCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            _weatherRequestCancellation = requestCancellation;
            var current = await _weatherService.GetCurrentAsync(location, requestCancellation.Token);
            if (_calendarWindowClosed) return;

            // Persist a new city only after the lookup succeeds, so a typo or
            // temporary network failure does not replace the last working location.
            if (saveLocation && !string.Equals(_settings.WeatherLocation, location, StringComparison.Ordinal))
            {
                _settings.WeatherLocation = location;
                _storage.Save(_settings);
            }

            WeatherPlaceText.Text = current.Location;
            WeatherTemperatureText.Text = $"{current.TemperatureC:0.#}°C";
            WeatherConditionText.Text = current.Condition;
            WeatherFeelsLikeText.Text = $"Feels like {current.FeelsLikeC:0.#}°C";
            WeatherHumidityText.Text = $"Humidity · {current.HumidityPercent}%";
            WeatherWindText.Text = $"Wind · {current.WindSpeedKmh:0.#} km/h";
            WeatherStatusText.Text = $"Updated {current.UpdatedAt:dd MMM · HH:mm} · Open-Meteo";
            UpdateWeatherForecast(current.Forecast);
            _weatherRefreshTimer.Start();
        }
        catch (OperationCanceledException)
        {
            if (!_calendarWindowClosed) WeatherStatusText.Text = "Weather request cancelled.";
        }
        catch (HttpRequestException ex)
        {
            if (!_calendarWindowClosed)
                WeatherStatusText.Text = "Weather needs an internet connection · " + ex.Message;
        }
        catch (Exception ex)
        {
            if (!_calendarWindowClosed)
                WeatherStatusText.Text = "Could not load weather · " + ex.Message;
        }
        finally
        {
            if (ReferenceEquals(_weatherRequestCancellation, requestCancellation))
                _weatherRequestCancellation = null;
            requestCancellation?.Dispose();
            _weatherRequestRunning = false;
            if (!_calendarWindowClosed) WeatherRefreshButton.IsEnabled = true;
        }
    }
}
