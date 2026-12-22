using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Business.TaskItem.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// A small Google that holds two lists, some tasks and events, hands out a new etag for each change and refuses a
// push whose etag is stale, as the real service does with If-Match.
internal sealed class FakeGoogle : IPlanningProvider
{
    private int counter;

    public string Id => "google";
    public string Name => "Google";
    public int MaxDescription => 8192;

    public bool Connected { get; set; } = true;

    // The stable ID of the connected account. Another value is another account.
    public string Subject { get; set; } = "account-1";
    public string? Account => Connected ? Subject : null;
    public Dictionary<string, TaskDto> Tasks { get; } = [];
    public Dictionary<string, GoogleEvent> Events { get; } = [];
    public Dictionary<string, string> Lists { get; } = new() { ["list-a"] = "Personal", ["list-b"] = "Work" };
    public List<string> Calls { get; } = [];
    public Queue<ApiErrorException> Failures { get; } = new();
    public Action<string>? OnPush { get; set; }

    // Called with the ID of a new event or task just before it is created, so a test can make Google already hold it.
    public Action<string>? OnCreate { get; set; }
    public List<(Guid Id, string Address, string Token)> Watches { get; } = [];
    public List<Guid> Stopped { get; } = [];
    public DateTimeOffset ChannelEnds { get; set; } = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    public string NextEtag() => "e" + ++counter;

    public TaskDto AddTask(
        string id,
        string title,
        string list = "list-a",
        string description = "",
        bool done = false
    ) =>
        Tasks[id] = new(
            id,
            NextEtag(),
            list,
            title,
            description,
            new DateOnly(2026, 12, 22),
            done,
            false,
            null,
            null,
            null,
            new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
            null,
            []
        );

    // A change made in Google, which gives the task a new etag.
    public void Edit(string id, string title, string? description = null) =>
        Tasks[id] = Tasks[id] with
        {
            Title = title,
            Description = description ?? Tasks[id].Description,
            Etag = NextEtag(),
        };

    public GoogleEvent AddEvent(string id, string title) =>
        Events[id] = new(
            id,
            NextEtag(),
            "confirmed",
            title,
            "",
            new(null, new DateTimeOffset(2026, 12, 22, 15, 0, 0, TimeSpan.Zero), "UTC"),
            new(null, new DateTimeOffset(2026, 12, 22, 16, 0, 0, TimeSpan.Zero), "UTC"),
            null,
            null,
            null,
            false,
            null,
            new(true),
            "",
            null,
            null,
            null,
            null,
            "https://calendar.example/event?eid=" + id,
            null,
            null,
            null
        );

    // Holds a read until the test lets it go, as a slow Google would.
    public Func<Task>? BeforeRead { get; set; }

    public int Reads { get; private set; }

    public async Task<ImportData?> Read(CancellationToken ct)
    {
        Reads++;
        if (BeforeRead != null)
        {
            await BeforeRead();
        }
        return Connected
            ? new(
                Lists.Select(pair => new TaskListDto(pair.Key, pair.Value)).ToArray(),
                Tasks.Values.ToArray(),
                Events.Values.Select(item => item.ToRemote()).ToArray()
            )
            : null;
    }

    private void Fail(string call)
    {
        Calls.Add(call);
        if (Failures.TryDequeue(out var error))
        {
            throw error;
        }
    }

    public Task<string> PushTask(TaskPush push, CancellationToken ct)
    {
        Fail("push:" + push.ExternalId);
        if (!Tasks.TryGetValue(push.ExternalId, out var current))
        {
            throw new ApiErrorException("task_missing", 404);
        }
        if (current.Etag != push.Etag)
        {
            throw ApiErrorException.Conflict;
        }
        OnPush?.Invoke(push.ExternalId);
        Tasks[push.ExternalId] = current with
        {
            Title = push.Title,
            Description = push.Description,
            DueDate = push.DueDate,
            Completed = push.Completed,
            Etag = NextEtag(),
        };
        return Task.FromResult(Tasks[push.ExternalId].Etag);
    }

    public Task DeleteTask(string externalId, string externalListId, string etag, CancellationToken ct)
    {
        Fail("delete:" + externalId);
        if (Tasks[externalId].Etag != etag)
        {
            throw ApiErrorException.Conflict;
        }
        Tasks.Remove(externalId);
        return Task.CompletedTask;
    }

    // One occurrence of a series is named by the series ID, an underscore and its original start, as Google names it.
    // Until it is edited it is not an event of its own: reading it answers a copy of the series.
    private static GoogleEvent.When Original(string id)
    {
        var key = id[(id.LastIndexOf('_') + 1)..];
        return key.Contains('T')
            ? new(
                null,
                DateTimeOffset.ParseExact(
                    key,
                    "yyyyMMdd'T'HHmmss'Z'",
                    null,
                    System.Globalization.DateTimeStyles.AssumeUniversal
                ),
                null
            )
            : new(DateOnly.ParseExact(key, "yyyyMMdd"), null, null);
    }

    private bool TryInstance(string id, out GoogleEvent master)
    {
        master = null!;
        var cut = id.LastIndexOf('_');
        return cut > 0
            && Events.TryGetValue(id[..cut], out var found)
            && found.Recurrence is { Length: > 0 }
            && (master = found) != null;
    }

    public Task<string> PushEvent(EventPush push, CancellationToken ct)
    {
        Fail("push:" + push.ExternalId);
        if (!Events.TryGetValue(push.ExternalId, out var current))
        {
            if (!TryInstance(push.ExternalId, out var master))
            {
                throw new ApiErrorException("calendar_event_missing", 404);
            }
            current = master with
            {
                Id = push.ExternalId,
                Etag = "instance",
                Recurrence = null,
                RecurringEventId = master.Id,
                OriginalStartTime = Original(push.ExternalId),
            };
        }
        if (current.Etag != push.Update.Etag)
        {
            throw ApiErrorException.Conflict;
        }
        var updated = current with
        {
            Summary = push.Update.Title,
            Description = push.Update.Description,
            Etag = NextEtag(),
        };
        if (push.Repeat is { } repeat && current.RecurringEventId == null)
        {
            // The same decision the Calendar adapter makes: a rule that already matches is not written again.
            var body = new System.Text.Json.Nodes.JsonObject();
            GoogleEventBody.Repeat(body, current, repeat);
            if (body["recurrence"] is System.Text.Json.Nodes.JsonArray lines)
            {
                var written = lines.Select(line => line!.GetValue<string>()).ToArray();
                updated = updated with { Recurrence = written.Length == 0 ? null : written };
            }
        }
        Events[push.ExternalId] = updated;
        return Task.FromResult(updated.Etag);
    }

    public Task DeleteEvent(string externalId, string etag, CancellationToken ct)
    {
        Fail("delete:" + externalId);
        if (Events.ContainsKey(externalId))
        {
            Events.Remove(externalId);
        }
        else if (TryInstance(externalId, out var master))
        {
            // Deleting an occurrence leaves a cancelled exception.
            Events[externalId] = master with
            {
                Id = externalId,
                Etag = NextEtag(),
                Status = "cancelled",
                Recurrence = null,
                RecurringEventId = master.Id,
                OriginalStartTime = Original(externalId),
            };
        }
        else
        {
            throw new ApiErrorException("calendar_event_missing", 404);
        }
        return Task.CompletedTask;
    }

    // Everything created here, in order, so a test can see that a record was created once.
    public List<string> Created { get; } = [];

    public Task<string> CreateList(string title, CancellationToken ct)
    {
        Fail("create-list:" + title);
        var id = "list-n" + ++counter;
        Lists[id] = title;
        Created.Add("list:" + title);
        return Task.FromResult(id);
    }

    public Task DeleteList(string externalId, CancellationToken ct)
    {
        Fail("delete-list:" + externalId);
        if (!Lists.Remove(externalId))
        {
            throw new ApiErrorException("task_missing", 404);
        }
        foreach (
            var id in Tasks.Where(pair => pair.Value.ListId == externalId).Select(pair => pair.Key).ToArray()
        )
        {
            Tasks.Remove(id);
        }
        return Task.CompletedTask;
    }

    public Task<int> CountListTasks(string externalId, CancellationToken ct)
    {
        Calls.Add("count-list:" + externalId);
        return Task.FromResult(Tasks.Values.Count(task => task.ListId == externalId));
    }

    public Task<Created> CreateTask(TaskCreate create, CancellationToken ct)
    {
        Fail("create-task:" + create.Title);
        if (!Lists.ContainsKey(create.ExternalListId))
        {
            throw new ApiErrorException("task_missing", 404);
        }
        var id = "task-n" + ++counter;
        Tasks[id] = new(
            id,
            NextEtag(),
            create.ExternalListId,
            create.Title,
            create.Description,
            create.DueDate,
            create.Completed,
            false,
            create.ExternalParentId,
            create.Deadline,
            null,
            new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero),
            null,
            []
        );
        Created.Add("task:" + create.Title);
        return Task.FromResult(new Created(id, Tasks[id].Etag));
    }

    public Task<Created> CreateEvent(EventCreate create, CancellationToken ct)
    {
        Fail("create-event:" + create.Draft.Title);
        OnCreate?.Invoke(create.Draft.Id);
        if (Events.TryGetValue(create.Draft.Id, out var held))
        {
            // An earlier create arrived and its answer was lost. The adapter answers with the event it finds.
            return Task.FromResult(new Created(held.Id, held.Etag));
        }
        var draft = create.Draft;
        var timed = draft.StartUtc != null;
        Events[draft.Id] = new(
            draft.Id,
            NextEtag(),
            "confirmed",
            draft.Title,
            draft.Description,
            new(draft.DueDate, draft.StartUtc, timed ? draft.Zone : null),
            new(draft.EndDate ?? draft.DueDate?.AddDays(1), draft.EndUtc, timed ? draft.Zone : null),
            null,
            null,
            create.Rule == null ? null : [create.Rule],
            false,
            null,
            new(true),
            draft.Location,
            draft.Visibility,
            draft.Transparency,
            draft.ColorId,
            new(draft.ReminderMode == "default", draft.Reminders),
            null,
            null,
            null,
            null
        );
        Created.Add("event:" + draft.Title);
        return Task.FromResult(new Created(draft.Id, Events[draft.Id].Etag));
    }

    public Task RenameList(string externalId, string title, CancellationToken ct)
    {
        Fail("rename:" + externalId);
        Lists[externalId] = title;
        return Task.CompletedTask;
    }

    public Task<TaskDto?> ReadTask(string externalId, string externalListId, CancellationToken ct) =>
        Task.FromResult(Tasks.GetValueOrDefault(externalId));

    public Task<RemoteEvent?> ReadEvent(string externalId, CancellationToken ct)
    {
        if (Events.TryGetValue(externalId, out var item))
        {
            return Task.FromResult<RemoteEvent?>(item.ToRemote());
        }
        // An occurrence that was never edited reads as a copy of its series with a fixed etag.
        if (TryInstance(externalId, out var master))
        {
            var copy = master with
            {
                Id = externalId,
                Etag = "instance",
                Recurrence = null,
                RecurringEventId = master.Id,
                OriginalStartTime = Original(externalId),
            };
            return Task.FromResult<RemoteEvent?>(copy.ToRemote());
        }
        return Task.FromResult<RemoteEvent?>(null);
    }

    public Task<RemoteEvent?> ReadOccurrence(
        string externalSeriesId,
        DateTimeOffset? originalStartUtc,
        DateOnly? originalStartDate,
        CancellationToken ct
    ) =>
        ReadEvent(
            GooglePlanningProvider.Occurrence(externalSeriesId, originalStartUtc, originalStartDate)!,
            ct
        );

    public Task<WatchChannel> Watch(Guid channelId, string address, string token, CancellationToken ct)
    {
        Calls.Add("watch");
        Watches.Add((channelId, address, token));
        return Task.FromResult(new WatchChannel("resource-" + channelId.ToString("N")[..6], ChannelEnds));
    }

    public Task StopChannel(Guid channelId, string resourceId, CancellationToken ct)
    {
        Stopped.Add(channelId);
        return Task.CompletedTask;
    }
}

internal static class FakeGoogleHost
{
    // The in-memory provider in place of the ones DayByDay ships with.
    public static void AddOnly(this IServiceCollection services, FakeGoogle google) =>
        services.RemoveAll<IPlanningProvider>().AddSingleton<IPlanningProvider>(google);
}
