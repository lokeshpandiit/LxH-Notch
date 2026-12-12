using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;

namespace LxH.Notch.Services;

/// <summary>
/// Reads and writes standard iCalendar (.ics) files and read-only HTTP(S) calendar feeds.
/// Imported feeds are kept separate from events created locally in LxH.
/// Common daily, weekly, monthly and yearly recurrence rules are expanded locally with a
/// bounded occurrence count. Unsupported recurrence extensions remain visible in Notes.
/// </summary>
public sealed class CalendarIcsSyncService
{
    private const int MaximumCalendarBytes = 2 * 1024 * 1024;
    private const int MaximumRecurrenceOccurrences = 100;
    private const int MaximumRecurrenceDaysScanned = 3660;
    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LxH-Notch/1.0");
        return client;
    }

    public async Task<IReadOnlyList<Models.CalendarEventItem>> DownloadAsync(
        string feedUrl, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(feedUrl?.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
            throw new ArgumentException("Enter a valid public HTTP or HTTPS calendar feed URL.", nameof(feedUrl));

        using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length > MaximumCalendarBytes)
            throw new InvalidOperationException("The calendar feed is larger than the 2 MB safety limit.");

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var content = await ReadBoundedAsync(stream, cancellationToken);
        return Parse(content, uri.AbsoluteUri);
    }

    public IReadOnlyList<Models.CalendarEventItem> ImportFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("The selected calendar file was not found.", path);
        if (info.Length > MaximumCalendarBytes)
            throw new InvalidOperationException("The calendar file is larger than the 2 MB safety limit.");
        return Parse(File.ReadAllText(path, Encoding.UTF8), "file:" + Path.GetFullPath(path));
    }

    public void ExportFile(string path, IEnumerable<Models.CalendarEventItem> events)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(events);
        var builder = new StringBuilder();
        builder.Append("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//LxH//Notch Calendar//EN\r\nCALSCALE:GREGORIAN\r\n");
        foreach (var item in events.OrderBy(item => item.StartAt))
        {
            if (string.IsNullOrWhiteSpace(item.Title) || item.StartAt == default) continue;
            var uid = string.IsNullOrWhiteSpace(item.ExternalUid) ? item.Id + "@lxh-notch" : item.ExternalUid;
            var utc = new DateTimeOffset(DateTime.SpecifyKind(item.StartAt, DateTimeKind.Local)).ToUniversalTime();
            builder.Append("BEGIN:VEVENT\r\nUID:").Append(Escape(uid)).Append("\r\n");
            builder.Append("DTSTAMP:").Append(DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)).Append("\r\n");
            builder.Append("DTSTART:").Append(utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)).Append("\r\n");
            builder.Append("SUMMARY:").Append(Escape(item.Title)).Append("\r\n");
            if (!string.IsNullOrWhiteSpace(item.Notes))
                builder.Append("DESCRIPTION:").Append(Escape(item.Notes)).Append("\r\n");
            builder.Append("END:VEVENT\r\n");
        }
        builder.Append("END:VCALENDAR\r\n");
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public IReadOnlyList<Models.CalendarEventItem> Parse(string content, string sourceKey)
    {
        if (string.IsNullOrWhiteSpace(content)) throw new InvalidOperationException("The calendar feed is empty.");
        if (Encoding.UTF8.GetByteCount(content) > MaximumCalendarBytes)
            throw new InvalidOperationException("The calendar feed is larger than the 2 MB safety limit.");

        var unfolded = new List<string>();
        foreach (var raw in content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (raw.Length == 0) continue;
            if ((raw[0] == ' ' || raw[0] == '\t') && unfolded.Count > 0)
                unfolded[^1] += raw[1..];
            else
                unfolded.Add(raw.TrimEnd());
        }

        var results = new List<Models.CalendarEventItem>();
        Dictionary<string, (string Parameters, string Value)>? current = null;
        foreach (var line in unfolded)
        {
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                current = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
                continue;
            }
            if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                if (current is not null)
                {
                    var item = BuildEvent(current, sourceKey);
                    if (item is not null)
                    {
                        results.Add(item);
                        results.AddRange(ExpandRecurringEvents(current, item));
                    }
                }
                current = null;
                continue;
            }
            if (current is null) continue;
            var separator = line.IndexOf(':');
            if (separator <= 0) continue;
            var left = line[..separator];
            var split = left.Split(';');
            var key = split[0].Trim().ToUpperInvariant();
            if (key.Length == 0) continue;
            current[key] = (string.Join(';', split.Skip(1)), line[(separator + 1)..]);
        }
        return results.OrderBy(item => item.StartAt).ToArray();
    }

    private static Models.CalendarEventItem? BuildEvent(
        Dictionary<string, (string Parameters, string Value)> values, string sourceKey)
    {
        if (!values.TryGetValue("DTSTART", out var startValue)) return null;
        if (values.TryGetValue("STATUS", out var status) && status.Value.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase))
            return null;
        if (!TryParseDate(startValue.Value, startValue.Parameters, out var start)) return null;
        var title = values.TryGetValue("SUMMARY", out var summary) ? Unescape(summary.Value) : "Calendar event";
        if (string.IsNullOrWhiteSpace(title)) title = "Calendar event";
        var notes = values.TryGetValue("DESCRIPTION", out var description) ? Unescape(description.Value) : string.Empty;
        if (values.TryGetValue("RRULE", out var recurrence))
            notes = string.IsNullOrWhiteSpace(notes) ? "Recurrence: " + recurrence.Value : notes + "\nRecurrence: " + recurrence.Value;
        var uid = values.TryGetValue("UID", out var uidValue) ? Unescape(uidValue.Value).Trim() : Guid.NewGuid().ToString("N");
        return new Models.CalendarEventItem
        {
            Title = title.Trim(),
            StartAt = DateTime.SpecifyKind(start, DateTimeKind.Local),
            Notes = notes,
            ExternalUid = uid,
            SourceKey = sourceKey
        };
    }


    /// <summary>
    /// Expands common RFC 5545 RRULE patterns into individual upcoming event entries.
    /// Work is bounded to 100 generated occurrences and ten years of date scanning.
    /// Advanced combinations (BYSETPOS, BYWEEKNO, RDATE/EXDATE and ordinal BYDAY)
    /// are left unexpanded but the original RRULE remains visible in Notes.
    /// </summary>
    private static IReadOnlyList<Models.CalendarEventItem> ExpandRecurringEvents(
        Dictionary<string, (string Parameters, string Value)> values,
        Models.CalendarEventItem source)
    {
        if (!values.TryGetValue("RRULE", out var recurrence)) return Array.Empty<Models.CalendarEventItem>();

        var rule = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in recurrence.Value.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            if (pair.Length == 2 && !string.IsNullOrWhiteSpace(pair[0]))
                rule[pair[0].Trim()] = pair[1].Trim();
        }

        if (!rule.TryGetValue("FREQ", out var frequency)) return Array.Empty<Models.CalendarEventItem>();
        frequency = frequency.ToUpperInvariant();
        if (frequency is not ("DAILY" or "WEEKLY" or "MONTHLY" or "YEARLY"))
            return Array.Empty<Models.CalendarEventItem>();

        var interval = TryGetPositiveInt(rule, "INTERVAL", out var parsedInterval)
            ? Math.Clamp(parsedInterval, 1, 365)
            : 1;
        var occurrenceLimit = TryGetPositiveInt(rule, "COUNT", out var count)
            ? Math.Clamp(count, 1, MaximumRecurrenceOccurrences)
            : MaximumRecurrenceOccurrences;
        DateTime? until = null;
        if (rule.TryGetValue("UNTIL", out var untilValue)
            && TryParseDate(untilValue, string.Empty, out var parsedUntil))
        {
            until = untilValue.Length == 8
                ? parsedUntil.Date.AddDays(1).AddTicks(-1)
                : parsedUntil;
        }

        var weekdays = ParseWeekdays(rule);
        if (frequency == "WEEKLY" && weekdays.Count == 0)
            weekdays.Add(source.StartAt.DayOfWeek);

        var monthDays = ParseIntList(rule, "BYMONTHDAY")
            .Where(day => day is >= -31 and <= 31 && day != 0)
            .Distinct()
            .ToArray();
        var months = ParseIntList(rule, "BYMONTH")
            .Where(month => month is >= 1 and <= 12)
            .Distinct()
            .ToArray();

        var start = source.StartAt;
        var firstWeekStart = start.Date.AddDays(-(((int)start.DayOfWeek + 6) % 7));
        var generated = new List<Models.CalendarEventItem>();
        var countedOccurrences = 1; // DTSTART is the first RRULE occurrence.

        for (var offset = 1; offset <= MaximumRecurrenceDaysScanned && generated.Count < MaximumRecurrenceOccurrences; offset++)
        {
            var date = start.Date.AddDays(offset);
            var candidate = false;

            switch (frequency)
            {
                case "DAILY":
                    candidate = offset % interval == 0;
                    break;

                case "WEEKLY":
                    var weekOffset = (int)((date.Date - firstWeekStart).TotalDays / 7);
                    candidate = weekOffset % interval == 0 && weekdays.Contains(date.DayOfWeek);
                    break;

                case "MONTHLY":
                    var monthOffset = (date.Year - start.Year) * 12 + date.Month - start.Month;
                    candidate = monthOffset > 0 && monthOffset % interval == 0
                        && IsMonthDayMatch(date, start.Day, monthDays);
                    break;

                case "YEARLY":
                    var yearOffset = date.Year - start.Year;
                    var allowedMonths = months.Length == 0 ? new[] { start.Month } : months;
                    candidate = yearOffset > 0 && yearOffset % interval == 0
                        && allowedMonths.Contains(date.Month)
                        && IsMonthDayMatch(date, start.Day, monthDays);
                    break;
            }

            if (!candidate) continue;
            var occurrence = date.Add(start.TimeOfDay);
            if (until is DateTime end && occurrence > end) break;
            countedOccurrences++;
            if (countedOccurrences > occurrenceLimit) break;

            generated.Add(new Models.CalendarEventItem
            {
                Title = source.Title,
                StartAt = DateTime.SpecifyKind(occurrence, DateTimeKind.Local),
                Notes = source.Notes,
                SourceKey = source.SourceKey,
                ExternalUid = source.ExternalUid + "#" + occurrence.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture)
            });
        }

        return generated;
    }

    private static bool TryGetPositiveInt(Dictionary<string, string> rule, string key, out int value)
    {
        value = 0;
        return rule.TryGetValue(key, out var raw)
            && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
            && value > 0;
    }

    private static IEnumerable<int> ParseIntList(Dictionary<string, string> rule, string key)
    {
        if (!rule.TryGetValue(key, out var raw)) return Array.Empty<int>();
        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                ? parsed : int.MinValue)
            .Where(value => value != int.MinValue);
    }

    private static HashSet<DayOfWeek> ParseWeekdays(Dictionary<string, string> rule)
    {
        var result = new HashSet<DayOfWeek>();
        if (!rule.TryGetValue("BYDAY", out var raw)) return result;
        foreach (var item in raw.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var code = item.Trim().ToUpperInvariant();
            if (code.Length != 2) continue; // Ordinal BYDAY values are intentionally not expanded.
            var day = code switch
            {
                "MO" => DayOfWeek.Monday,
                "TU" => DayOfWeek.Tuesday,
                "WE" => DayOfWeek.Wednesday,
                "TH" => DayOfWeek.Thursday,
                "FR" => DayOfWeek.Friday,
                "SA" => DayOfWeek.Saturday,
                "SU" => DayOfWeek.Sunday,
                _ => (DayOfWeek?)null
            };
            if (day is DayOfWeek valid) result.Add(valid);
        }
        return result;
    }

    private static bool IsMonthDayMatch(DateTime date, int defaultDay, IReadOnlyList<int> monthDays)
    {
        if (monthDays.Count == 0) return date.Day == defaultDay;
        var daysInMonth = DateTime.DaysInMonth(date.Year, date.Month);
        return monthDays.Any(day => day > 0 ? day == date.Day : daysInMonth + day + 1 == date.Day);
    }

    private static bool TryParseDate(string value, string parameters, out DateTime local)
    {
        local = default;
        var clean = value.Trim();
        var invariant = CultureInfo.InvariantCulture;
        if (clean.Length == 8 && DateTime.TryParseExact(clean, "yyyyMMdd", invariant, DateTimeStyles.None, out var day))
        {
            local = day.Date;
            return true;
        }

        var formats = new[] { "yyyyMMdd'T'HHmmss'Z'", "yyyyMMdd'T'HHmm'Z'" };
        if (clean.EndsWith('Z') && DateTime.TryParseExact(clean, formats, invariant, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc))
        {
            local = utc.ToLocalTime();
            return true;
        }

        if (!DateTime.TryParseExact(clean, new[] { "yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm" },
                invariant, DateTimeStyles.None, out var floating))
            return false;

        var zoneToken = parameters.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(part => part.StartsWith("TZID=", StringComparison.OrdinalIgnoreCase));
        if (zoneToken is null)
        {
            local = DateTime.SpecifyKind(floating, DateTimeKind.Local);
            return true;
        }

        var zoneId = zoneToken[5..].Trim().Trim('"');
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
            var utcDate = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(floating, DateTimeKind.Unspecified), zone);
            local = utcDate.ToLocalTime();
            return true;
        }
        catch
        {
            local = DateTime.SpecifyKind(floating, DateTimeKind.Local);
            return true;
        }
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,")
            .Replace("\r\n", "\\n").Replace("\n", "\\n").Replace("\r", "\\n");

    private static string Unescape(string value)
    {
        var result = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 1 < value.Length)
            {
                var next = value[++i];
                result.Append(next switch { 'n' or 'N' => '\n', '\\' => '\\', ';' => ';', ',' => ',', _ => next });
            }
            else result.Append(value[i]);
        }
        return result.ToString();
    }

    private static async Task<string> ReadBoundedAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int count;
        while ((count = await stream.ReadAsync(chunk.AsMemory(0, chunk.Length), cancellationToken)) > 0)
        {
            if (buffer.Length + count > MaximumCalendarBytes)
                throw new InvalidOperationException("The calendar feed is larger than the 2 MB safety limit.");
            await buffer.WriteAsync(chunk.AsMemory(0, count), cancellationToken);
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
