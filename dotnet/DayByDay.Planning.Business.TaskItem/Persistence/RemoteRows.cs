using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.Entities;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Writes what a provider holds into the rows of this app.
internal static class RemoteRows
{
    public static TaskEntry NewTask(
        Guid userId,
        string provider,
        TaskDto task,
        Guid id,
        Guid listId,
        Guid? parent,
        long position,
        DateTimeOffset now
    )
    {
        var row = new TaskEntry
        {
            Id = id,
            UserId = userId,
            Title = "",
            Description = "",
            RemindersJson = "[]",
            LinksJson = "[]",
            Source = "import",
            SyncState = SyncStates.Synced,
            CreatedUtc = task.CreatedUtc ?? task.UpdatedUtc ?? now,
            UpdatedUtc = now,
            Version = 1,
            Provider = provider,
            ExternalId = task.Id,
        };
        Fill(row, task, listId, parent, position, now);
        return row;
    }

    // A repeat rule belongs to this app. A provider's plain task never sets or clears it.
    public static void Fill(
        TaskEntry row,
        TaskDto task,
        Guid listId,
        Guid? parent,
        long position,
        DateTimeOffset now
    )
    {
        row.ListId = listId;
        row.ParentId = parent;
        row.Title = task.Title;
        row.Description = task.Description;
        row.DueDate = task.DueDate;
        row.Deadline = task.Deadline;
        row.Completed = task.Completed;
        row.CompletedUtc = task.Completed ? task.CompletedUtc ?? task.UpdatedUtc ?? now : null;
        row.Position = position;
        row.ReadOnly = task.ReadOnly;
        // A copy that this app made has no links there, so a provider without them says nothing about the ones here.
        row.LinksJson = task.Links.Length > 0 ? PlanningJson.Write(task.Links) : row.LinksJson;
        row.WebLink = task.WebLink;
        row.ExternalEtag = task.Etag;
        row.SyncState = SyncStates.Synced;
        row.LastSyncedUtc = now;
    }

    // An event that was never stored. Its first copy makes it version 1.
    public static EventEntry NewEvent(
        Guid userId,
        string provider,
        RemoteEvent item,
        Guid id,
        Guid calendarId,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            CalendarId = calendarId,
            Title = "",
            Description = "",
            Location = "",
            Visibility = "default",
            Transparency = "opaque",
            ReminderMode = "default",
            RemindersJson = "[]",
            AttendeesJson = "[]",
            Source = "import",
            SyncState = SyncStates.Synced,
            Version = 0,
            CreatedUtc = item.CreatedUtc ?? now,
            UpdatedUtc = now,
            Provider = provider,
            ExternalId = item.Id,
        };

    // Many meetings have their link only in the place or the text.
    public static string? JoinLink(RemoteEvent item) =>
        item.MeetingLink ?? MeetingLinks.Find(item.Location, item.Description);

    // Answers false for a remote event that has no usable time.
    public static bool Fill(
        EventEntry row,
        RemoteEvent item,
        Guid? series,
        RemoteEvent? master,
        CalendarEntry calendar,
        DateTimeOffset now
    )
    {
        var timed = item.Start?.Utc != null;
        if (item.Start == null || item.End == null || (item.Start.Date == null && !timed))
        {
            // A cancelled occurrence has no times of its own. It takes the series' length at its original start.
            return item.Cancelled
                && series != null
                && master is { Start: not null, End: not null }
                && FillCancelled(row, item, series.Value, master, calendar, now);
        }
        row.CalendarId = calendar.Id;
        row.Title = item.Title;
        row.Description = item.Description;
        row.Location = item.Location;
        row.StartUtc = timed ? item.Start.Utc : null;
        row.EndUtc = timed ? item.End.Utc : null;
        row.StartDate = timed ? null : item.Start.Date;
        row.EndDate = timed ? null : item.End.Date;
        row.Zone = timed ? item.Start.Zone ?? master?.Start?.Zone ?? calendar.Zone : null;
        row.RecurrenceRule = series == null ? item.RecurrenceRule : null;
        row.SeriesId = series;
        row.OriginalStartUtc = series != null ? item.OriginalStart?.Utc : null;
        row.OriginalStartDate = series != null ? item.OriginalStart?.Date : null;
        row.Cancelled = item.Cancelled;
        row.Visibility = item.Visibility;
        row.Transparency = item.Transparency;
        row.ColorId = item.ColorId;
        row.ReminderMode = item.ReminderMode;
        row.RemindersJson = PlanningJson.Write(item.Reminders);
        row.AttendeesJson = PlanningJson.Write(item.Attendees);
        // A link set here is never sent, so a provider without one says nothing about it.
        row.MeetingLink = JoinLink(item) ?? row.MeetingLink;
        row.WebLink = item.WebLink;
        row.Completed = item.Completed;
        row.ReadOnly = item.ReadOnly;
        row.ExternalEtag = item.Etag;
        row.SyncState = SyncStates.Synced;
        row.LastSyncedUtc = now;
        return series != null ? row.OriginalStartUtc != null || row.OriginalStartDate != null
            : timed ? row.EndUtc != null
            : row.EndDate != null;
    }

    private static bool FillCancelled(
        EventEntry row,
        RemoteEvent item,
        Guid series,
        RemoteEvent master,
        CalendarEntry calendar,
        DateTimeOffset now
    )
    {
        var keyUtc = item.OriginalStart?.Utc;
        var keyDate = item.OriginalStart?.Date;
        if ((keyUtc == null) == (keyDate == null))
        {
            return false;
        }
        row.CalendarId = calendar.Id;
        row.Title = master.Title;
        row.Description = master.Description;
        row.Location = master.Location;
        row.StartUtc = keyUtc;
        row.EndUtc = keyUtc + (master.End!.Utc!.Value - master.Start!.Utc!.Value);
        row.StartDate = keyDate;
        row.EndDate = keyDate?.AddDays(master.End.Date!.Value.DayNumber - master.Start.Date!.Value.DayNumber);
        row.Zone = keyUtc != null ? master.Start.Zone ?? calendar.Zone : null;
        row.SeriesId = series;
        row.OriginalStartUtc = keyUtc;
        row.OriginalStartDate = keyDate;
        row.Cancelled = true;
        row.ExternalEtag = item.Etag;
        row.SyncState = SyncStates.Synced;
        row.LastSyncedUtc = now;
        return true;
    }
}
