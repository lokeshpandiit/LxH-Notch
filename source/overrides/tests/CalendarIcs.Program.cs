using System.Text;
using LxH.Notch.Services;

var service = new CalendarIcsSyncService();
var sample = """
BEGIN:VCALENDAR
VERSION:2.0
BEGIN:VEVENT
UID:study-1@example.test
DTSTART:20261213T120000Z
SUMMARY:Study\, timer
DESCRIPTION:First line
 second line
RRULE:FREQ=WEEKLY
END:VEVENT
BEGIN:VEVENT
UID:all-day@example.test
DTSTART;VALUE=DATE:20261214
SUMMARY:All day event
END:VEVENT
BEGIN:VEVENT
UID:cancelled@example.test
DTSTART:20261215T080000Z
STATUS:CANCELLED
SUMMARY:Cancelled
END:VEVENT
END:VCALENDAR
""";

var parsed = service.Parse(sample, "test-feed");
Assert(parsed.Count == 2, "Cancelled events must be excluded and valid VEVENTs retained.");
var timed = parsed.Single(item => item.ExternalUid == "study-1@example.test");
Assert(timed.Title == "Study, timer", "Escaped commas must be decoded.");
Assert(timed.StartAt.ToUniversalTime() == new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc),
    "UTC DTSTART must be converted to local time without changing the instant.");
Assert(timed.Notes.Contains("First linesecond line", StringComparison.Ordinal),
    "Folded iCalendar lines must be unfolded.");
Assert(timed.Notes.Contains("Recurrence: FREQ=WEEKLY", StringComparison.Ordinal),
    "Recurrence rules must be preserved for the user.");
var allDay = parsed.Single(item => item.ExternalUid == "all-day@example.test");
Assert(allDay.StartAt.Date == new DateTime(2026, 12, 14), "All-day values must preserve their calendar date.");

var root = Path.Combine(Path.GetTempPath(), "LxH-Calendar-SelfTest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var path = Path.Combine(root, "calendar.ics");
    service.ExportFile(path, parsed);
    var reimported = service.ImportFile(path);
    Assert(reimported.Count == 2, "Exported calendar must be importable again.");
    Assert(reimported.Any(item => item.Title == "Study, timer"), "Export/import must preserve event titles.");

    var limitRejected = false;
    try { service.Parse(new string('x', 2 * 1024 * 1024 + 1), "oversized"); }
    catch (InvalidOperationException) { limitRejected = true; }
    Assert(limitRejected, "Oversized calendar feeds must be rejected.");
}
finally
{
    try { Directory.Delete(root, recursive: true); } catch { }
}

Console.WriteLine("PASS: iCalendar parse, escaping, folded lines, UTC/all-day times, cancellation, recurrence retention, round-trip export and size limits.");

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
