using System.Collections.ObjectModel;
using LxH.Notch.Models;
using LxH.Notch.Services;

namespace LxH.Notch.Models
{
public sealed class CalendarEventItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public DateTime StartAt { get; set; }
    public string Notes { get; set; } = string.Empty;
    public bool ReminderSent { get; set; }

    public string DisplayText => $"{StartAt:ddd, dd MMM · HH:mm}  |  {Title}"
        + (string.IsNullOrWhiteSpace(Notes) ? string.Empty : $"\n{Notes}");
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
                     .OrderBy(x => x.StartAt))
            Events.Add(item);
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

    public bool Remove(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        var item = Events.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal));
        if (item is null) return false;
        Events.Remove(item);
        Persist();
        return true;
    }

    /// <summary>Returns and marks reminders due within the five-minute lead window.</summary>
    public IReadOnlyList<CalendarEventItem> TakeDueReminders(DateTime now)
    {
        var due = Events
            .Where(x => !x.ReminderSent && x.StartAt >= now && x.StartAt <= now.AddMinutes(5))
            .OrderBy(x => x.StartAt)
            .ToArray();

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
