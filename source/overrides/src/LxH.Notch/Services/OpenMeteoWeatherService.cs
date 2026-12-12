using System.Net.Http;
using System.Text.Json;

namespace LxH.Notch.Services;

public sealed record CurrentWeather(
    string Location,
    double TemperatureC,
    double FeelsLikeC,
    int HumidityPercent,
    double WindSpeedKmh,
    string Condition,
    DateTimeOffset UpdatedAt);

/// <summary>Key-free current weather using Open-Meteo geocoding and forecast APIs.</summary>
public sealed class OpenMeteoWeatherService
{
    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LxH-Notch/1.0");
        return client;
    }

    public async Task<CurrentWeather> GetCurrentAsync(string location, CancellationToken cancellationToken = default)
    {
        var query = (location ?? string.Empty).Trim();
        if (query.Length is < 2 or > 100)
            throw new ArgumentException("Enter a city or town name.", nameof(location));

        var geoUrl = "https://geocoding-api.open-meteo.com/v1/search?name="
            + Uri.EscapeDataString(query) + "&count=1&language=en&format=json";
        using var geo = JsonDocument.Parse(await Client.GetStringAsync(geoUrl, cancellationToken));
        if (!geo.RootElement.TryGetProperty("results", out var results)
            || results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0)
            throw new InvalidOperationException($"No matching place found for “{query}”.");

        var place = results[0];
        var latitude = place.GetProperty("latitude").GetDouble();
        var longitude = place.GetProperty("longitude").GetDouble();
        var name = place.TryGetProperty("name", out var nameValue) ? nameValue.GetString() : query;
        var admin = place.TryGetProperty("admin1", out var adminValue) ? adminValue.GetString() : null;
        var country = place.TryGetProperty("country", out var countryValue) ? countryValue.GetString() : null;
        var label = string.Join(", ", new[] { name, admin, country }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());

        var url = $"https://api.open-meteo.com/v1/forecast?latitude={latitude.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
            + $"&longitude={longitude.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
            + "&current=temperature_2m,relative_humidity_2m,apparent_temperature,weather_code,wind_speed_10m&timezone=auto";
        using var forecast = JsonDocument.Parse(await Client.GetStringAsync(url, cancellationToken));
        var current = forecast.RootElement.GetProperty("current");
        return new CurrentWeather(
            label,
            current.GetProperty("temperature_2m").GetDouble(),
            current.GetProperty("apparent_temperature").GetDouble(),
            current.GetProperty("relative_humidity_2m").GetInt32(),
            current.GetProperty("wind_speed_10m").GetDouble(),
            DescribeCode(current.GetProperty("weather_code").GetInt32()),
            current.TryGetProperty("time", out var time) && DateTimeOffset.TryParse(time.GetString(), out var parsed)
                ? parsed : DateTimeOffset.Now);
    }

    private static string DescribeCode(int code) => code switch
    {
        0 => "Clear sky",
        1 => "Mainly clear",
        2 => "Partly cloudy",
        3 => "Overcast",
        45 or 48 => "Fog",
        51 or 53 or 55 => "Drizzle",
        56 or 57 => "Freezing drizzle",
        61 or 63 or 65 => "Rain",
        66 or 67 => "Freezing rain",
        71 or 73 or 75 or 77 => "Snow",
        80 or 81 or 82 => "Rain showers",
        85 or 86 => "Snow showers",
        95 => "Thunderstorm",
        96 or 99 => "Thunderstorm with hail",
        _ => "Current conditions"
    };
}
