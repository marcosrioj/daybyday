using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Business.TaskItem.Persistence;

namespace DayByDay.Planning.Business.TaskItem.Sync;

internal sealed class GoogleSyncGateway(
    GoogleTasks tasks,
    GoogleCalendar calendar,
    GoogleTaskOccurrences occurrences,
    TimeProvider clock
) : IGoogleSync
{
    // Repeating tasks are only visible through scheduled dates, so a year ahead is read in windows of 62 days.
    private const int Windows = 6;
    private const int Window = 62;

    public async Task<ImportData?> Read(CancellationToken ct)
    {
        var page = await tasks.List(ct);
        if (!page.Connected)
        {
            return null;
        }
        var events = await calendar.ReadAll(ct);
        var rows = new List<GoogleTaskOccurrences.ScheduledTask>();
        var start = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-1);
        for (var index = 0; index < Windows; index++)
        {
            var from = start.AddDays(index * Window);
            if (await occurrences.ReadRange(from, from.AddDays(Window), ct) is not { } window)
            {
                break;
            }
            rows.AddRange(window);
        }
        return new(page.Lists, page.Tasks, rows, events ?? []);
    }

    public Task<string> PushTask(TaskPush push, CancellationToken ct) =>
        tasks.UpdateEtag(
            push.GoogleId,
            new GoogleTaskUpdateRequestDto(
                push.Etag,
                push.GoogleListId,
                push.Title,
                push.Description,
                push.DueDate,
                push.Completed,
                push.Deadline,
                push.Deadline == null
            ),
            ct
        );

    public async Task DeleteTask(string googleId, string googleListId, string etag, CancellationToken ct) =>
        await tasks.Delete(googleId, googleListId, etag, ct);

    public async Task<string> PushEvent(EventPush push, CancellationToken ct)
    {
        await calendar.Update(push.GoogleId, push.Update, ct, push.Repeat);
        return (await calendar.Get(push.GoogleId, ct)).Etag;
    }

    public async Task<string> CreateEvent(EventCreate create, CancellationToken ct)
    {
        var id = await calendar.Create(create.Draft, ct, create.Rule);
        return (await calendar.Get(id, ct)).Etag;
    }

    public async Task<Created> CreateTask(TaskCreate create, CancellationToken ct)
    {
        var id = await tasks.Create(
            new GoogleTaskCreateRequestDto(
                create.GoogleListId,
                create.Title,
                create.Description,
                create.DueDate,
                create.Completed,
                create.GoogleParentId,
                create.Deadline
            ),
            ct
        );
        return new(id, (await tasks.Get(id, create.GoogleListId, ct)).Etag);
    }

    public Task<string> CreateList(string title, CancellationToken ct) => tasks.CreateList(title, ct);

    public Task DeleteList(string googleId, CancellationToken ct) => tasks.DeleteList(googleId, ct);

    public Task<int> CountListTasks(string googleId, CancellationToken ct) => tasks.CountTasks(googleId, ct);

    public async Task DeleteEvent(string googleId, string etag, CancellationToken ct) =>
        await calendar.Delete(googleId, etag, ct);

    public Task RenameList(string googleId, string title, CancellationToken ct) =>
        tasks.RenameList(googleId, title, ct);

    public async Task<string?> ReadTask(string googleId, string googleListId, CancellationToken ct)
    {
        try
        {
            return PlanningJson.Write(await tasks.Get(googleId, googleListId, ct));
        }
        catch (ApiErrorException error) when (error.Message == "google_task_missing")
        {
            return null;
        }
    }

    public async Task<string?> ReadEvent(string googleId, CancellationToken ct)
    {
        try
        {
            return PlanningJson.Write(await calendar.Get(googleId, ct));
        }
        catch (ApiErrorException error) when (error.Message == "calendar_event_missing")
        {
            return null;
        }
    }

    public async Task<WatchChannel> Watch(Guid channelId, string address, string token, CancellationToken ct)
    {
        var channel = await calendar.Watch(channelId, address, token, ct);
        return new(channel.ResourceId, channel.Expires);
    }

    public Task StopChannel(Guid channelId, string resourceId, CancellationToken ct) =>
        calendar.StopChannel(channelId, resourceId, ct);
}
