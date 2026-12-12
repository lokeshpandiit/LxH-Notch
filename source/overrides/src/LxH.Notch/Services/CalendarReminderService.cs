using System.Collections.ObjectModel;
using LxH.Notch.Models;

namespace LxH.Notch.Models
{
public sealed class CalendarEventItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public DateTime StartAt { get; set; }
    public string Notes { get; set; } = string.Empty;
    public bool ReminderSent { get; set; }
    public string ExternalUid { get; set; } = string.Empty;
    public string SourceKey { get; set; } = string.Empty;
    public string DisplayText => $"{StartAt:ddd, dd MMM · HH:mm}  |  {Title}"
        + (string.IsNullOrWhiteSpace(Notes) ? string.Empty : $"\n{Notes}")
        + (string.IsNullOrWhiteSpace(SourceKey) ? string.Empty : "  · synced");
}
}

namespace LxH.Notch.Services
{
public sealed class CalendarReminderService
{
    private readonly SettingsService _storage;
    public ObservableCollection<CalendarEventItem> Events { get; } = new();

    public CalendarReminderService(SettingsService storage)
    {
        _storage = storage;
        foreach (var item in _storage.LoadList<CalendarEventItem>(_storage.CalendarPath)
                     .Where(x => !string.IsNullOrWhiteSpace(x.Id) && !string.IsNullOrWhiteSpace(x.Title))
                     .OrderBy(x => x.StartAt)) Events.Add(item);
    }

    public CalendarEventItem Add(string title, DateTime startAt, string? notes)
    {
        var item = new CalendarEventItem
        {
            Title = title.Trim(),
            StartAt = DateTime.SpecifyKind(startAt, DateTimeKind.Local),
            Notes = (notes ?? string.Empty).Trim(),
            ReminderSent = false
        };
        Events.Add(item);
        Sort();
        Persist();
        return item;
    }

    public int ReplaceExternalSource(string sourceKey, IEnumerable<CalendarEventItem> imported)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        var prior = Events
            .Where(item => string.Equals(item.SourceKey, sourceKey, StringComparison.OrdinalIgnoreCase))
            .GroupBy(item => item.ExternalUid, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        foreach (var old in Events.Where(item => string.Equals(item.SourceKey, sourceKey, StringComparison.OrdinalIgnoreCase)).ToArray())
            Events.Remove(old);

        var added = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in imported.Where(item => !string.IsNullOrWhiteSpace(item.Title) && item.StartAt != default).OrderBy(item => item.StartAt))
        {
            var uid = string.IsNullOrWhiteSpace(item.ExternalUid) ? item.Id : item.ExternalUid;
            if (!seen.Add(uid)) continue;
            if (prior.TryGetValue(uid, out var previous) && previous.StartAt == item.StartAt)
                item.ReminderSent = previous.ReminderSent;
            item.SourceKey = sourceKey;
            item.ExternalUid = uid;
            item.Id = Guid.NewGuid().ToString("N");
            Events.Add(item);
            added++;
        }
        Sort();
        Persist();
        return added;
    }

    public bool Remove(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        var item = Events.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal));
        if (item is null) return false;
        Events.Remove(item);
        Persist();
        return true;
    }

    public IReadOnlyList<CalendarEventItem> TakeDueReminders(DateTime now)
    {
        var due = Events.Where(x => !x.ReminderSent && x.StartAt >= now && x.StartAt <= now.AddMinutes(5))
            .OrderBy(x => x.StartAt).ToArray();
        if (due.Length == 0) return Array.Empty<CalendarEventItem>();
        foreach (var item in due) item.ReminderSent = true;
        Persist();
        return due;
    }

    private void Sort()
    {
        var ordered = Events.OrderBy(x => x.StartAt).ToArray();
        Events.Clear();
        foreach (var item in ordered) Events.Add(item);
    }

    private void Persist() => _storage.SaveList(_storage.CalendarPath, Events);
}
}
