using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Items;

// Reads tasks and events of the current user through the planner's own services, so a message never knows more than the
// person does.
internal sealed class PlannerItems(
    ITasksService tasks,
    ICalendarService calendar,
    IRecordsService records,
    IEventPatchService events,
    ITaskPatchService patches,
    OperationContext operations,
    ILookupDigest digest
)
{
    // How far ahead an event can be that a text is about, how many events and tasks are looked through, and how many dates
    // of one repeating event count.
    private const int Days = 60;
    private const int Page = 100;
    private const int MaxNear = 500;
    private const int MaxDates = 3;

    // The item with its canonical ID, or null when it does not exist any more.
    public async Task<PlannerItem?> Find(string? kind, string? id, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 256)
        {
            return null;
        }
        try
        {
            return kind switch
            {
                ConversationEntry.Task => Of(await tasks.Find(id, ct)),
                ConversationEntry.Event => Of(await calendar.Get(id, ct)),
                _ => null,
            };
        }
        catch (ApiErrorException error) when (error.Status == 404)
        {
            return null;
        }
    }

    public async Task<PlannerItem> Get(string? kind, string? id, CancellationToken ct) =>
        await Find(kind, id, ct) ?? throw new ApiErrorException("message_record_missing", 404);

    // The record that a request names with both fields or with none.
    public async Task<PlannerItem?> Named(string? kind, string? id, CancellationToken ct)
    {
        if (kind == null && id == null)
        {
            return null;
        }
        if (kind is not (ConversationEntry.Task or ConversationEntry.Event) || string.IsNullOrWhiteSpace(id))
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "itemId",
                "Send itemKind, task or event, together with itemId."
            );
        }
        var item = await Get(kind, id, ct);
        return item.Series ? throw new ApiErrorException("message_occurrence_required", 409) : item;
    }

    // The records that these messages of one provider made, by the ID of the message. One that was deleted is missing.
    public async Task<List<(string ExternalId, PlannerItem Item)>> Made(
        string provider,
        string[] externalIds,
        CancellationToken ct
    )
    {
        var found = new List<(string, PlannerItem)>();
        foreach (var part in externalIds.Chunk(PlanningLimits.MaxRecords))
        {
            foreach (var row in await records.Made(provider, part, ct))
            {
                if (await Find(row.Kind, row.Id, ct) is { } item)
                {
                    found.Add((row.ExternalId, item));
                }
            }
        }
        return found;
    }

    // The present titles and times of several items by kind and canonical ID. One that was deleted is missing.
    public async Task<Dictionary<(string Kind, string Id), RecordSummaryDto>> Titles(
        IEnumerable<(string Kind, string Id)> names,
        CancellationToken ct
    )
    {
        var found = new Dictionary<(string Kind, string Id), RecordSummaryDto>();
        foreach (var part in names.Distinct().Chunk(PlanningLimits.MaxRecords))
        {
            var kinds = part.ToLookup(name => name.Kind, name => name.Id);
            foreach (
                var row in await records.Find(
                    [.. kinds[ConversationEntry.Task]],
                    [.. kinds[ConversationEntry.Event]],
                    ct
                )
            )
            {
                found[(row.Kind, row.Id)] = row;
            }
        }
        return found;
    }

    // What the user linked to these conversations, the first link first. A deleted one is left out and is back when the
    // user undoes that.
    public async Task<ILookup<Guid, RecordSummaryDto>> Linked(
        MessagesDbContext db,
        Guid[] threads,
        CancellationToken ct
    )
    {
        var rows = await db
            .Links.AsNoTracking()
            .Where(row => threads.Contains(row.ConversationId))
            .OrderBy(row => row.CreatedUtc)
            .ThenBy(row => row.ItemId)
            .ToArrayAsync(ct);
        var titles = await Titles(rows.Select(row => (row.ItemKind, row.ItemId)), ct);
        return rows.Where(row => titles.ContainsKey((row.ItemKind, row.ItemId)))
            .ToLookup(row => row.ConversationId, row => titles[(row.ItemKind, row.ItemId)]);
    }

    // What a text can be about besides the items of its conversation: the events from yesterday on for some weeks, a
    // repeating one by its next dates, and the open tasks.
    public async Task<List<PlannerItem>> Near(DateTimeOffset now, TimeZoneInfo zone, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var found = new List<PlannerItem>();
        var dates = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var offset = 0; offset < MaxNear; offset += Page)
        {
            var page = await calendar.Search(
                new(today.AddDays(-1), today.AddDays(Days), zone.Id, Offset: offset, Limit: Page),
                ct
            );
            found.AddRange(page.Events.Where(row => !row.Completed && IsNext(row)).Select(Of));
            if (!page.HasMore)
            {
                break;
            }
        }
        for (var offset = 0; offset < MaxNear; offset += Page)
        {
            var page = await tasks.Search(new(Status: "open", Offset: offset, Limit: Page), ct);
            found.AddRange(page.Tasks.OfType<TaskDto>().Select(Of));
            if (!page.HasMore)
            {
                break;
            }
        }
        return found;

        bool IsNext(CalendarEventDto row)
        {
            if (row.SeriesId is not { } series)
            {
                return true;
            }
            if (row.EndUtc is { } end ? end <= now : row.DueDate < today)
            {
                return false;
            }
            var date = dates[series] = dates.GetValueOrDefault(series) + 1;
            return date <= MaxDates;
        }
    }

    // Adds what a message is about. One message is one source, so the planner may answer with the record that it has of it
    // already, and then Existing says so.
    public async Task<(PlannerItem Item, bool Existing)> Add(SortingRules.Offer offer, CancellationToken ct)
    {
        if (offer.Kind == ConversationEntry.Task)
        {
            var task = await Create(offer, ct);
            var existing = operations.Existing;
            return (await Get(ConversationEntry.Task, task, ct), existing);
        }
        var id = await calendar.Create(
            new(
                Guid.NewGuid().ToString("N"),
                offer.Title,
                offer.Notes,
                offer.Zone,
                offer.Date,
                offer.Date?.AddDays(1),
                offer.StartUtc,
                offer.EndUtc,
                Location: offer.Location,
                MeetingLink: offer.MeetingLink,
                Provider: offer.Provider,
                ExternalId: offer.ExternalId
            ),
            ct
        );
        var known = operations.Existing;
        return (await Get(ConversationEntry.Event, id, ct), known);
    }

    // The list is the one that the user chose for new tasks, and they can have deleted it since.
    private async Task<string> Create(SortingRules.Offer offer, CancellationToken ct)
    {
        try
        {
            return await tasks.Create(
                new(
                    offer.ListId,
                    offer.Title,
                    offer.Notes,
                    offer.Date,
                    false,
                    Provider: offer.Provider,
                    ExternalId: offer.ExternalId
                ),
                ct
            );
        }
        catch (ApiErrorException error) when (error.Status == 404)
        {
            throw new ApiErrorException("message_list_missing", 404);
        }
    }

    // Makes a change that the user accepted. The version of the item says that it still is what they saw.
    public Task<string> Change(
        PlannerItem item,
        SortingRules.Proposal change,
        string zone,
        CancellationToken ct
    )
    {
        if (item.IsTask)
        {
            var task = new TaskPatchDto { Etag = item.Version };
            if (change.Date != null)
            {
                task.DueDate = change.Date;
            }
            if (change.Note != null)
            {
                task.DescriptionAppend = change.Note;
            }
            return patches.Patch(item.Id, task, ct);
        }
        var patch = new EventPatchDto { Etag = item.Version };
        if (change.StartUtc != null)
        {
            patch.StartUtc = change.StartUtc;
            patch.EndUtc = change.EndUtc;
            if (item.StartUtc == null)
            {
                // An event for a whole day has no time zone yet.
                patch.Zone = zone;
            }
        }
        if (change.Date != null)
        {
            patch.DueDate = change.Date;
        }
        if (change.Location != null)
        {
            patch.Location = change.Location;
        }
        if (change.Note != null)
        {
            patch.DescriptionAppend = change.Note;
        }
        return events.Patch(item.Id, patch, ct);
    }

    // A digest of what a message says about the item. It says nothing by itself and stays the same after a new key.
    public string Facts(PlannerItem item) => digest.Of(item.About, "sms.item");

    private static PlannerItem Of(TaskDto task) =>
        new(
            ConversationEntry.Task,
            task.Id,
            task.Title,
            null,
            null,
            task.DueDate,
            [.. (task.Reminders ?? []).Select(reminder => reminder.AtUtc)],
            task.Etag,
            task.Recurrence != null,
            false,
            task.ReadOnly,
            task.Completed,
            task.ItemsTotal > task.ItemsChecked,
            task.ListId
        );

    private static PlannerItem Of(CalendarEventDto item) =>
        new(
            ConversationEntry.Event,
            item.Id,
            item.Title,
            item.StartUtc,
            item.EndUtc,
            item.DueDate,
            [],
            item.Etag,
            item.Recurring,
            item.Recurring && item.Id == item.SeriesId,
            item.ReadOnly,
            item.Completed,
            false,
            null
        )
        {
            Location = item.Location,
        };
}
