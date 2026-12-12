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
RRULE:FREQ=WEEKLY;COUNT=3;BYDAY=SU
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
Assert(parsed.Count == 4, "Cancelled events must be excluded and weekly recurrence instances expanded.");
var timed = parsed.Single(item => item.ExternalUid == "study-1@example.test");
Assert(timed.Title == "Study, timer", "Escaped commas must be decoded.");
Assert(timed.StartAt.ToUniversalTime() == new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc),
    "UTC DTSTART must be converted to local time without changing the instant.");
Assert(timed.Notes.Contains("First linesecond line", StringComparison.Ordinal),
    "Folded iCalendar lines must be unfolded.");
Assert(timed.Notes.Contains("Recurrence: FREQ=WEEKLY;COUNT=3;BYDAY=SU", StringComparison.Ordinal),
    "Recurrence rules must be preserved for the user.");
var weekly = parsed.Where(item => item.ExternalUid.StartsWith("study-1@example.test", StringComparison.Ordinal)).OrderBy(item => item.StartAt).ToArray();
Assert(weekly.Length == 3, "COUNT=3 must include DTSTART and create exactly two following instances.");
Assert(weekly.Select(item => item.StartAt.Day).SequenceEqual(new[] { 13, 20, 27 }),
    "Weekly BYDAY expansion must preserve the scheduled weekday.");
Assert(weekly.Select(item => item.ExternalUid).Distinct().Count() == 3,
    "Expanded calendar instances must receive unique identities.");
var allDay = parsed.Single(item => item.ExternalUid == "all-day@example.test");
Assert(allDay.StartAt.Date == new DateTime(2026, 12, 14), "All-day values must preserve their calendar date.");

var root = Path.Combine(Path.GetTempPath(), "LxH-Calendar-SelfTest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var path = Path.Combine(root, "calendar.ics");
    service.ExportFile(path, parsed);
    var reimported = service.ImportFile(path);
    Assert(reimported.Count == 4, "Exported expanded calendar must be importable again.");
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
