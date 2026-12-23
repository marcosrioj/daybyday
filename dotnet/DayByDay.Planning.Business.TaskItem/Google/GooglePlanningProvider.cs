using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Sync;

namespace DayByDay.Planning.Business.TaskItem.Google;

// Google Tasks and the primary Google Calendar behind the shared provider contract.
internal sealed class GooglePlanningProvider(
    GoogleTasks tasks,
    GoogleCalendar calendar,
    IPlanningCredentials credentials
) : IPlanningProvider
{
    public const string ProviderId = "google";

    public string Id => ProviderId;

    public string Name => "Google";

    public int MaxDescription => GoogleTaskBody.MaxDescription;

    public string? Account => credentials.Account(ProviderId);

    public async Task<ImportData?> Read(CancellationToken ct)
    {
        return await tasks.List(ct) is { } page
            ? new(page.Lists, page.Tasks, (await calendar.ReadAll(ct) ?? []).Select(Remote).ToArray())
            : null;
    }

    public Task<string> PushTask(TaskPush push, CancellationToken ct) =>
        tasks.Update(
            push.ExternalId,
            new TaskUpdateRequestDto(
                push.Etag,
                push.ExternalListId,
                push.Title,
                push.Description,
                push.DueDate,
                push.Completed,
                push.Deadline,
                push.Deadline == null
            ),
            ct
        );

    public Task DeleteTask(string externalId, string externalListId, string etag, CancellationToken ct) =>
        tasks.Delete(externalId, externalListId, etag, ct);

    public async Task<Created> MoveTask(TaskMove move, CancellationToken ct)
    {
        var (id, etag) = await tasks.Move(
            move.ExternalId,
            move.Etag,
            move.FromListId,
            move.ToListId,
            move.ExternalParentId,
            ct
        );
        return new(id, etag);
    }

    public async Task<string> PushEvent(EventPush push, CancellationToken ct)
    {
        await calendar.Update(push.ExternalId, push.Update, ct, push.Repeat);
        return (await calendar.Get(push.ExternalId, ct)).Etag;
    }

    public async Task<string?> RestoreEvent(EventPush push, CancellationToken ct)
    {
        try
        {
            await calendar.Restore(push.ExternalId, push.Update, push.Repeat, ct);
            return (await calendar.Get(push.ExternalId, ct)).Etag;
        }
        catch (ApiErrorException error) when (error.Message == "calendar_event_missing")
        {
            return null;
        }
    }

    // Google keeps the ID the draft carries. When it already exists, an earlier create reached Google and its answer
    // was lost, or the event was deleted there and comes back.
    public async Task<Created> CreateEvent(EventCreate create, CancellationToken ct)
    {
        try
        {
            var id = await calendar.Create(create.Draft, ct, create.Rule);
            return new(id, (await calendar.Get(id, ct)).Etag);
        }
        catch (ApiErrorException error) when (error.Status == 409)
        {
            var id = create.Draft.Id;
            if (await ReadEvent(id, ct) is { } held)
            {
                return new(id, held.Etag);
            }
            if (await RestoreEvent(new(id, Edit(create.Draft), new(create.Rule)), ct) is { } etag)
            {
                return new(id, etag);
            }
            throw;
        }
    }

    // The draft of a new event as an edit of the event that has its ID.
    private static CalendarUpdateRequestDto Edit(CalendarCreateRequestDto draft) =>
        new(
            "",
            draft.Id,
            draft.Title,
            draft.Description,
            draft.Zone,
            draft.DueDate,
            draft.EndDate,
            draft.StartUtc,
            draft.EndUtc,
            "none",
            draft.Location,
            draft.Visibility,
            draft.Transparency,
            draft.ColorId,
            draft.ReminderMode,
            draft.Reminders
        );

    public async Task<Created> CreateTask(TaskCreate create, CancellationToken ct)
    {
        var id = await tasks.Create(
            new TaskCreateRequestDto(
                create.ExternalListId,
                create.Title,
                create.Description,
                create.DueDate,
                create.Completed,
                create.ExternalParentId,
                create.Deadline
            ),
            ct
        );
        return new(id, (await tasks.Get(id, create.ExternalListId, ct)).Etag);
    }

    public Task<string> CreateList(string title, CancellationToken ct) => tasks.CreateList(title, ct);

    public Task DeleteList(string externalId, CancellationToken ct) => tasks.DeleteList(externalId, ct);

    public Task<int> CountListTasks(string externalId, CancellationToken ct) =>
        tasks.CountTasks(externalId, ct);

    public Task DeleteEvent(string externalId, string etag, CancellationToken ct) =>
        calendar.Delete(externalId, etag, ct);

    public Task RenameList(string externalId, string title, CancellationToken ct) =>
        tasks.RenameList(externalId, title, ct);

    public async Task<TaskDto?> ReadTask(string externalId, string externalListId, CancellationToken ct)
    {
        try
        {
            return await tasks.Get(externalId, externalListId, ct);
        }
        catch (ApiErrorException error) when (error.Message == "task_missing")
        {
            return null;
        }
    }

    public async Task<RemoteEvent?> ReadEvent(string externalId, CancellationToken ct) =>
        await Find(externalId, ct) is { Cancelled: false } item ? item : null;

    private async Task<RemoteEvent?> Find(string externalId, CancellationToken ct)
    {
        try
        {
            return Remote(await calendar.Find(externalId, ct));
        }
        catch (ApiErrorException error) when (error.Message == "calendar_event_missing")
        {
            return null;
        }
    }

    // Google names an occurrence by its series, an underscore and the original start in UTC, or its date.
    public async Task<RemoteEvent?> ReadOccurrence(
        string externalSeriesId,
        DateTimeOffset? originalStartUtc,
        DateOnly? originalStartDate,
        CancellationToken ct
    ) =>
        Occurrence(externalSeriesId, originalStartUtc, originalStartDate) is { } id
            ? await Find(id, ct)
            : null;

    internal static string? Occurrence(string series, DateTimeOffset? startUtc, DateOnly? startDate) =>
        startUtc is { } instant
            ? series
                + "_"
                + instant.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)
        : startDate is { } day ? series + "_" + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
        : null;

    public async Task<WatchChannel> Watch(Guid channelId, string address, string token, CancellationToken ct)
    {
        var channel = await calendar.Watch(channelId, address, token, ct);
        return new(channel.ResourceId, channel.Expires);
    }

    public Task StopChannel(Guid channelId, string resourceId, CancellationToken ct) =>
        calendar.StopChannel(channelId, resourceId, ct);

    private static RemoteEvent Remote(GoogleEvent item) => item.ToRemote();
}
