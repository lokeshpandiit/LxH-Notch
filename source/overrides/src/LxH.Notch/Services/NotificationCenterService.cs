using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using LxH.Notch.Models;

namespace LxH.Notch.Services;

/// <summary>Persistent local inbox for LxH alerts and events.</summary>
public sealed class NotificationCenterService
{
    private readonly string _path;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public ObservableCollection<AppNotification> Entries { get; } = new();
    public event EventHandler? Changed;

    public NotificationCenterService(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(_path))
            {
                var saved = JsonSerializer.Deserialize<List<AppNotification>>(File.ReadAllText(_path)) ?? new();
                foreach (var item in saved.OrderByDescending(x => x.CreatedAt).Take(100))
                    Entries.Add(item);
            }
        }
        catch { /* A corrupt inbox must not prevent the Notch from starting. */ }
    }

    public void Add(string title, string message, string kind = "Info")
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(message)) return;

        if (Entries.Any(x =>
            string.Equals(x.Title, title, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Message, message, StringComparison.OrdinalIgnoreCase)
            && DateTime.Now - x.CreatedAt < TimeSpan.FromMinutes(2)))
            return;

        Entries.Insert(0, new AppNotification
        {
            Title = title.Trim(),
            Message = message.Trim(),
            Kind = kind,
            CreatedAt = DateTime.Now
        });
        while (Entries.Count > 100) Entries.RemoveAt(Entries.Count - 1);
        Persist();
    }

    public void Clear()
    {
        Entries.Clear();
        Persist();
    }

    private void Persist()
    {
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(_path, JsonSerializer.Serialize(Entries.ToList(), Options));
        }
        catch { /* Inbox storage must never interrupt timers or alerts. */ }
        Changed?.Invoke(this, EventArgs.Empty);
    }
}