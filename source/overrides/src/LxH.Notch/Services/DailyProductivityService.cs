using System.IO;
using System.Globalization;
using System.Text.Json;

namespace LxH.Notch.Services;

public sealed record ProductivitySnapshot(
    int Score,
    int StudySeconds,
    double GoalHours,
    int CompletedTasks,
    int TotalTasks,
    bool HasData,
    string Summary);

/// <summary>Reads the original Study Mode JSON records without changing them.</summary>
public sealed class DailyProductivityService
{
    public ProductivitySnapshot Read(string studyDirectory, DateTime now)
    {
        var configPath = Path.Combine(studyDirectory, "config.json");
        var recordsPath = Path.Combine(studyDirectory, "daily_study_record.json");
        var tasksPath = Path.Combine(studyDirectory, "tasks.json");

        var goalHours = 8.0;
        var resetTime = new TimeOnly(6, 0);
        try
        {
            if (File.Exists(configPath))
            {
                using var config = JsonDocument.Parse(File.ReadAllText(configPath));
                if (config.RootElement.TryGetProperty("ideal_study_hours", out var goal)
                    && goal.TryGetDouble(out var parsedGoal) && parsedGoal is > 0 and <= 24)
                    goalHours = parsedGoal;
                if (config.RootElement.TryGetProperty("daily_reset_time", out var reset)
                    && reset.ValueKind == JsonValueKind.String
                    && TimeOnly.TryParse(reset.GetString(), CultureInfo.InvariantCulture, out var parsedReset))
                    resetTime = parsedReset;
            }
        }
        catch { /* Use the Study engine's defaults if configuration is not readable. */ }

        var studyDay = now.TimeOfDay < resetTime.ToTimeSpan() ? now.Date.AddDays(-1) : now.Date;
        var key = studyDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var seconds = 0;
        var hasRecord = false;

        try
        {
            if (File.Exists(recordsPath))
            {
                using var records = JsonDocument.Parse(File.ReadAllText(recordsPath));
                if (records.RootElement.ValueKind == JsonValueKind.Object
                    && records.RootElement.TryGetProperty(key, out var record)
                    && record.ValueKind == JsonValueKind.Object
                    && record.TryGetProperty("study_seconds", out var value)
                    && value.TryGetInt32(out var parsed))
                {
                    seconds = Math.Max(0, parsed);
                    hasRecord = true;
                }
            }
        }
        catch { }

        var completed = 0;
        var total = 0;
        try
        {
            if (File.Exists(tasksPath))
            {
                using var tasks = JsonDocument.Parse(File.ReadAllText(tasksPath));
                if (tasks.RootElement.TryGetProperty("tasks", out var items) && items.ValueKind == JsonValueKind.Array)
                {
                    foreach (var task in items.EnumerateArray())
                    {
                        if (task.ValueKind != JsonValueKind.Object) continue;
                        total++;
                        if (task.TryGetProperty("completed", out var done) && done.ValueKind == JsonValueKind.True)
                            completed++;
                    }
                }
            }
        }
        catch { }

        var studyPercent = Math.Clamp(seconds / (goalHours * 3600.0) * 100.0, 0, 100);
        var taskPercent = total > 0 ? completed * 100.0 / total : studyPercent;
        var score = (int)Math.Round(total > 0 ? studyPercent * 0.7 + taskPercent * 0.3 : studyPercent);
        var hasData = hasRecord || total > 0;
        var duration = TimeSpan.FromSeconds(seconds);
        var summary = hasData
            ? $"{(int)duration.TotalHours}h {duration.Minutes:00}m study / {goalHours:0.#}h goal · {completed}/{total} tasks"
            : "Start Study Mode to begin today's tracking";

        return new ProductivitySnapshot(score, seconds, goalHours, completed, total, hasData, summary);
    }
}