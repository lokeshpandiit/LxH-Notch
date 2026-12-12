namespace LxH.Notch.Models;

public sealed class CalendarEventItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public DateTime StartAt { get; set; }
    public string Notes { get; set; } = string.Empty;
    public string ExternalUid { get; set; } = string.Empty;
    public string SourceKey { get; set; } = string.Empty;
}
