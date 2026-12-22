using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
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

    public async Task<string> PushEvent(EventPush push, CancellationToken ct)
    {
        await calendar.Update(push.ExternalId, push.Update, ct, push.Repeat);
        return (await calendar.Get(push.ExternalId, ct)).Etag;
    }

    // Google keeps the ID the draft carries. When it already exists, an earlier create reached Google and its answer
    // was lost.
    public async Task<Created> CreateEvent(EventCreate create, CancellationToken ct)
    {
        try
        {
            var id = await calendar.Create(create.Draft, ct, create.Rule);
            return new(id, (await calendar.Get(id, ct)).Etag);
        }
        catch (ApiErrorException error) when (error.Status == 409)
        {
            var held = await ReadEvent(create.Draft.Id, ct);
            if (held == null)
            {
                throw;
            }
            return new(held.Id, held.Etag);
        }
    }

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

    public async Task<RemoteEvent?> ReadEvent(string externalId, CancellationToken ct)
    {
        try
        {
            return Remote(await calendar.Get(externalId, ct));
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
            ? await ReadEvent(id, ct)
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
