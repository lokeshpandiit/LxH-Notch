namespace LxH.Notch.Models;

public sealed class AppNotification
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Kind { get; set; } = "Info";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string DisplayText => $"{CreatedAt:HH:mm} · {Title} — {Message}";
}