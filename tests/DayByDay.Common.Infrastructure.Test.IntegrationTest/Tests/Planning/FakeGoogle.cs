using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// A small Google that holds two lists, some tasks and events, hands out a new etag for each change and refuses a
// push whose etag is stale, as the real service does with If-Match.
internal sealed class FakeGoogle : IGoogleSync
{
    private int counter;

    public bool Connected { get; set; } = true;
    public Dictionary<string, GoogleTaskDto> Tasks { get; } = [];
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

    public GoogleTaskDto AddTask(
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
                Lists.Select(pair => new GoogleTaskListDto(pair.Key, pair.Value)).ToArray(),
                Tasks.Values.ToArray(),
                [],
                Events.Values.ToArray()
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
        Fail("push:" + push.GoogleId);
        if (!Tasks.TryGetValue(push.GoogleId, out var current))
        {
            throw new ApiErrorException("google_task_missing", 404);
        }
        if (current.Etag != push.Etag)
        {
            throw ApiErrorException.Conflict;
        }
        OnPush?.Invoke(push.GoogleId);
        Tasks[push.GoogleId] = current with
        {
            Title = push.Title,
            Description = push.Description,
            DueDate = push.DueDate,
            Completed = push.Completed,
            Etag = NextEtag(),
        };
        return Task.FromResult(Tasks[push.GoogleId].Etag);
    }

    public Task DeleteTask(string googleId, string googleListId, string etag, CancellationToken ct)
    {
        Fail("delete:" + googleId);
        if (Tasks[googleId].Etag != etag)
        {
            throw ApiErrorException.Conflict;
        }
        Tasks.Remove(googleId);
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
        Fail("push:" + push.GoogleId);
        if (!Events.TryGetValue(push.GoogleId, out var current))
        {
            if (!TryInstance(push.GoogleId, out var master))
            {
                throw new ApiErrorException("calendar_event_missing", 404);
            }
            current = master with
            {
                Id = push.GoogleId,
                Etag = "instance",
                Recurrence = null,
                RecurringEventId = master.Id,
                OriginalStartTime = Original(push.GoogleId),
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
        Events[push.GoogleId] = updated;
        return Task.FromResult(updated.Etag);
    }

    public Task DeleteEvent(string googleId, string etag, CancellationToken ct)
    {
        Fail("delete:" + googleId);
        if (Events.ContainsKey(googleId))
        {
            Events.Remove(googleId);
        }
        else if (TryInstance(googleId, out var master))
        {
            // Deleting an occurrence leaves a cancelled exception.
            Events[googleId] = master with
            {
                Id = googleId,
                Etag = NextEtag(),
                Status = "cancelled",
                Recurrence = null,
                RecurringEventId = master.Id,
                OriginalStartTime = Original(googleId),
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

    public Task DeleteList(string googleId, CancellationToken ct)
    {
        Fail("delete-list:" + googleId);
        if (!Lists.Remove(googleId))
        {
            throw new ApiErrorException("google_task_missing", 404);
        }
        foreach (
            var id in Tasks.Where(pair => pair.Value.ListId == googleId).Select(pair => pair.Key).ToArray()
        )
        {
            Tasks.Remove(id);
        }
        return Task.CompletedTask;
    }

    public Task<int> CountListTasks(string googleId, CancellationToken ct)
    {
        Calls.Add("count-list:" + googleId);
        return Task.FromResult(Tasks.Values.Count(task => task.ListId == googleId));
    }

    public Task<Created> CreateTask(TaskCreate create, CancellationToken ct)
    {
        Fail("create-task:" + create.Title);
        if (!Lists.ContainsKey(create.GoogleListId))
        {
            throw new ApiErrorException("google_task_missing", 404);
        }
        var id = "task-n" + ++counter;
        Tasks[id] = new(
            id,
            NextEtag(),
            create.GoogleListId,
            create.Title,
            create.Description,
            create.DueDate,
            create.Completed,
            false,
            create.GoogleParentId,
            create.Deadline,
            null,
            new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero),
            null,
            []
        );
        Created.Add("task:" + create.Title);
        return Task.FromResult(new Created(id, Tasks[id].Etag));
    }

    public Task<string> CreateEvent(EventCreate create, CancellationToken ct)
    {
        Fail("create-event:" + create.Draft.Title);
        OnCreate?.Invoke(create.Draft.Id);
        if (Events.ContainsKey(create.Draft.Id))
        {
            throw ApiErrorException.Conflict;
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
        return Task.FromResult(Events[draft.Id].Etag);
    }

    public Task RenameList(string googleId, string title, CancellationToken ct)
    {
        Fail("rename:" + googleId);
        Lists[googleId] = title;
        return Task.CompletedTask;
    }

    public Task<string?> ReadTask(string googleId, string googleListId, CancellationToken ct) =>
        Task.FromResult(Tasks.TryGetValue(googleId, out var task) ? PlanningJson.Write(task) : null);

    public Task<string?> ReadEvent(string googleId, CancellationToken ct)
    {
        if (Events.TryGetValue(googleId, out var item))
        {
            return Task.FromResult<string?>(JsonSerializer.Serialize(item, PlanningJson.Options));
        }
        // An occurrence that was never edited reads as a copy of its series with a fixed etag.
        if (TryInstance(googleId, out var master))
        {
            var copy = master with
            {
                Id = googleId,
                Etag = "instance",
                Recurrence = null,
                RecurringEventId = master.Id,
                OriginalStartTime = Original(googleId),
            };
            return Task.FromResult<string?>(JsonSerializer.Serialize(copy, PlanningJson.Options));
        }
        return Task.FromResult<string?>(null);
    }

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
