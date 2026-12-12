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
            var saved = AtomicFileStorage.ReadJson<List<AppNotification>>(_path, Options) ?? new();
            foreach (var item in saved.OrderByDescending(x => x.CreatedAt).Take(100))
                Entries.Add(item);
        }
        catch { /* A damaged inbox must not prevent the Notch from starting. */ }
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
        Persist(clearBackup: true);
    }

    private void Persist(bool clearBackup = false)
    {
        try
        {
            AtomicFileStorage.WriteJson(_path, Entries.ToList(), Options);
            if (clearBackup) AtomicFileStorage.DeleteBackup(_path);
        }
        catch { /* Inbox storage must never interrupt timers or alerts. */ }
        finally { Changed?.Invoke(this, EventArgs.Empty); }
    }
}