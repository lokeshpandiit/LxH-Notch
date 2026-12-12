using System.Text.Json;
using LxH.Notch.Services;

var root = Path.Combine(Path.GetTempPath(), "LxH-Analytics-SelfTest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var today = DateOnly.FromDateTime(DateTime.Today);
    var seed = new Dictionary<string, Dictionary<string, long>>
    {
        [today.ToString("yyyy-MM-dd")] = new()
        {
            ["brave"] = 120,
            ["notepad"] = 60,
            ["app,with\"quotes"] = 30
        },
        [today.AddDays(-1).ToString("yyyy-MM-dd")] = new()
        {
            ["brave"] = 300
        },
        [today.AddDays(-10).ToString("yyyy-MM-dd")] = new()
        {
            ["old-app"] = 999
        }
    };
    var dataPath = Path.Combine(root, "screen-time.json");
    File.WriteAllText(dataPath, JsonSerializer.Serialize(seed));

    var service = new ScreenTimeService(root);
    var todayReport = service.GetAnalytics(1);
    Assert(todayReport.TotalSeconds == 210, "Today analytics must include only today's seconds.");
    Assert(todayReport.Applications.Count == 3, "Today analytics must aggregate all process names.");
    Assert(todayReport.DailyUsage.Count == 1, "A one-day range must return one daily bucket.");

    var week = service.GetAnalytics(7);
    Assert(week.TotalSeconds == 510, "Seven-day analytics must include today and yesterday only.");
    Assert(week.Applications.Single(app => app.Application == "brave").TotalSeconds == 420,
        "Per-app aggregates must combine the selected days.");
    Assert(week.DailyUsage.Count == 7 && week.DailyUsage.Sum(day => day.TotalSeconds) == 510,
        "Daily series must include empty days and reconcile to the total.");

    var month = service.GetAnalytics(30);
    Assert(month.TotalSeconds == 1509, "Thirty-day analytics must include the older seeded day.");
    Assert(month.Applications.Single(app => app.Application == "old-app").TotalSeconds == 999,
        "Older process usage must be retained in the 30-day range.");

    var csvPath = Path.Combine(root, "report.csv");
    service.ExportCsv(csvPath, 7);
    var csv = File.ReadAllText(csvPath);
    Assert(csv.Contains("\"app,with\"\"quotes\"", StringComparison.Ordinal),
        "CSV export must quote commas and escape embedded quotes.");
    Assert(!csv.Contains("old-app", StringComparison.Ordinal),
        "A seven-day CSV must exclude data outside the selected range.");

    File.Copy(dataPath, dataPath + ".bak", overwrite: true);
    service.ClearHistory();
    Assert(!File.Exists(dataPath) && !File.Exists(dataPath + ".bak"),
        "Clear history must remove active and backup screen-time data.");
    Assert(service.GetAnalytics(30).TotalSeconds == 0,
        "Cleared screen-time analytics must be empty.");

    Assert(SystemDetailService.FormatBytes(1536) == "1.5 KB",
        "Disk/network byte formatting must use readable binary units.");
    Assert(SystemDetailService.FormatRate(1024) == "1.0 KB/s",
        "Network rate formatting must include the per-second unit.");

    Console.WriteLine("PASS: 1/7/30-day screen-time totals, app/day aggregation, CSV escaping/range, clear/backup cleanup and disk/network formatting.");
}
finally
{
    try { Directory.Delete(root, recursive: true); } catch { }
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
