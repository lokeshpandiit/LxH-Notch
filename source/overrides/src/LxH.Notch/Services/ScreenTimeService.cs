using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace LxH.Notch.Services;

public sealed record ScreenTimeSummary(long TotalSeconds, string? TopApplication, long TopApplicationSeconds, int ApplicationCount);
public sealed record ScreenTimeApplicationUsage(string Application, long TotalSeconds);
public sealed record ScreenTimeDailyUsage(DateOnly Date, long TotalSeconds);
public sealed record ScreenTimeAnalytics(int Days, long TotalSeconds, IReadOnlyList<ScreenTimeApplicationUsage> Applications, IReadOnlyList<ScreenTimeDailyUsage> DailyUsage);

/// <summary>
/// Opt-in, local-only foreground application usage tracker.
/// Stores process names and elapsed seconds only; no window titles or user content are collected.
/// </summary>
public sealed class ScreenTimeService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly HashSet<string> ExcludedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "dwm", "winlogon", "LogonUI", "LockApp",
        "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchIndexer",
        "TextInputHost", "RuntimeBroker", "ApplicationFrameHost", "LxH.Notch"
    };

    private readonly string _filePath;
    private readonly Dictionary<string, Dictionary<string, long>> _days = new(StringComparer.Ordinal);
    private long _lastCaptureTimestamp;
    private long _unflushedSeconds;
    private string _lastCaptureDate = DateTime.Today.ToString("yyyy-MM-dd");

    public ScreenTimeService(string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        _filePath = Path.Combine(dataDirectory, "screen-time.json");
        Load();
    }

    public void CaptureForegroundApplication()
    {
        var timestamp = Stopwatch.GetTimestamp();
        var elapsedSeconds = _lastCaptureTimestamp == 0
            ? 0
            : Stopwatch.GetElapsedTime(_lastCaptureTimestamp, timestamp).TotalSeconds;
        _lastCaptureTimestamp = timestamp;

        // Do not count sleeping/idle periods or large UI-thread delays as active application usage.
        if (elapsedSeconds <= 0 || elapsedSeconds > 20 || IsUserIdle(TimeSpan.FromMinutes(5))) return;

        var window = GetForegroundWindow();
        if (window == IntPtr.Zero) return;
        _ = GetWindowThreadProcessId(window, out var processId);
        if (processId == 0 || processId == Environment.ProcessId) return;

        string processName;
        try
        {
            using var process = Process.GetProcessById(unchecked((int)processId));
            processName = process.ProcessName;
        }
        catch { return; }

        if (string.IsNullOrWhiteSpace(processName) || ExcludedProcesses.Contains(processName)) return;

        var today = DateTime.Today.ToString("yyyy-MM-dd");
        if (!string.Equals(today, _lastCaptureDate, StringComparison.Ordinal))
        {
            _lastCaptureDate = today;
            _lastCaptureTimestamp = timestamp;
            Flush();
            return;
        }

        if (!_days.TryGetValue(today, out var applications))
        {
            applications = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            _days[today] = applications;
        }

        var seconds = Math.Clamp((long)Math.Round(elapsedSeconds), 1, 10);
        applications[processName] = applications.GetValueOrDefault(processName) + seconds;
        _unflushedSeconds += seconds;
        if (_unflushedSeconds >= 30) Flush();
    }

    public ScreenTimeSummary GetTodaySummary()
    {
        var today = DateTime.Today.ToString("yyyy-MM-dd");
        if (!_days.TryGetValue(today, out var applications) || applications.Count == 0)
            return new ScreenTimeSummary(0, null, 0, 0);

        var top = applications.OrderByDescending(pair => pair.Value).First();
        return new ScreenTimeSummary(applications.Values.Sum(), top.Key, top.Value, applications.Count);
    }

    /// <summary>Returns a complete daily series and app totals for the requested local-day range.</summary>
    public ScreenTimeAnalytics GetAnalytics(int days)
    {
        days = Math.Clamp(days, 1, 30);
        var firstDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-(days - 1)));
        var byApplication = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var byDay = new List<ScreenTimeDailyUsage>(days);
        long total = 0;

        for (var offset = 0; offset < days; offset++)
        {
            var date = firstDate.AddDays(offset);
            var key = date.ToString("yyyy-MM-dd");
            var dayTotal = 0L;
            if (_days.TryGetValue(key, out var apps))
            {
                foreach (var pair in apps)
                {
                    if (pair.Value <= 0) continue;
                    byApplication[pair.Key] = byApplication.GetValueOrDefault(pair.Key) + pair.Value;
                    dayTotal += pair.Value;
                }
            }
            byDay.Add(new ScreenTimeDailyUsage(date, dayTotal));
            total += dayTotal;
        }

        var applications = byApplication
            .OrderByDescending(pair => pair.Value)
            .Select(pair => new ScreenTimeApplicationUsage(pair.Key, pair.Value))
            .ToArray();
        return new ScreenTimeAnalytics(days, total, applications, byDay);
    }

    /// <summary>Exports process-name usage totals only; no window titles or user content are included.</summary>
    public void ExportCsv(string path, int days)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var firstDate = DateTime.Today.AddDays(-Math.Clamp(days, 1, 30) + 1);
        var builder = new StringBuilder("Date,Application,Seconds,Duration\r\n");
        foreach (var day in _days.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!DateOnly.TryParseExact(day.Key, "yyyy-MM-dd", out var date)
                || date.ToDateTime(TimeOnly.MinValue) < firstDate.Date) continue;
            foreach (var app in day.Value.OrderByDescending(pair => pair.Value))
            {
                var name = app.Key.Replace("\"", "\"\"");
                builder.Append(day.Key).Append(",\"").Append(name).Append("\",")
                    .Append(app.Value).Append(",")
                    .Append(TimeSpan.FromSeconds(app.Value).ToString(@"d\.hh\:mm\:ss"))
                    .Append("\r\n");
            }
        }
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    public void ClearHistory()
    {
        _days.Clear();
        _unflushedSeconds = 0;
        _lastCaptureTimestamp = Stopwatch.GetTimestamp();
        try { AtomicFileStorage.DeleteFileAndBackup(_filePath); }
        catch { Flush(); }
    }

    public void Flush()
    {
        try
        {
            var cutoff = DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd");
            foreach (var oldDate in _days.Keys.Where(date => string.CompareOrdinal(date, cutoff) < 0).ToArray())
                _days.Remove(oldDate);
            AtomicFileStorage.WriteJson(_filePath, _days, JsonOptions);
            _unflushedSeconds = 0;
        }
        catch { /* Keep in-memory data and retry on the next flush. */ }
    }

    private void Load()
    {
        try
        {
            var loaded = AtomicFileStorage.ReadJson<Dictionary<string, Dictionary<string, long>>>(_filePath, JsonOptions);
            if (loaded is null) return;
            foreach (var day in loaded)
            {
                if (!DateOnly.TryParseExact(day.Key, "yyyy-MM-dd", out _)) continue;
                var safe = day.Value
                    .Where(pair => !string.IsNullOrWhiteSpace(pair.Key) && pair.Value > 0)
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
                if (safe.Count > 0) _days[day.Key] = safe;
            }
        }
        catch { /* Start empty only when both the file and its backup are damaged. */ }
    }

    private static bool IsUserIdle(TimeSpan threshold)
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return false;
        var idleMilliseconds = unchecked((uint)Environment.TickCount - info.Time);
        return idleMilliseconds > threshold.TotalMilliseconds;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size; public uint Time; }

    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
