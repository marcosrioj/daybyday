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

    public Task<ImportData?> Read(CancellationToken ct) =>
        Task.FromResult<ImportData?>(
            Connected
                ? new(
                    Lists.Select(pair => new GoogleTaskListDto(pair.Key, pair.Value)).ToArray(),
                    Tasks.Values.ToArray(),
                    [],
                    Events.Values.ToArray()
                )
                : null
        );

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

    public Task<string> PushEvent(EventPush push, CancellationToken ct)
    {
        Fail("push:" + push.GoogleId);
        var current = Events[push.GoogleId];
        if (current.Etag != push.Update.Etag)
        {
            throw ApiErrorException.Conflict;
        }
        Events[push.GoogleId] = current with
        {
            Summary = push.Update.Title,
            Description = push.Update.Description,
            Etag = NextEtag(),
        };
        return Task.FromResult(Events[push.GoogleId].Etag);
    }

    public Task DeleteEvent(string googleId, string etag, CancellationToken ct)
    {
        Fail("delete:" + googleId);
        Events.Remove(googleId);
        return Task.CompletedTask;
    }

    public Task RenameList(string googleId, string title, CancellationToken ct)
    {
        Fail("rename:" + googleId);
        Lists[googleId] = title;
        return Task.CompletedTask;
    }

    public Task<string?> ReadTask(string googleId, string googleListId, CancellationToken ct) =>
        Task.FromResult(Tasks.TryGetValue(googleId, out var task) ? PlanningJson.Write(task) : null);

    public Task<string?> ReadEvent(string googleId, CancellationToken ct) =>
        Task.FromResult(
            Events.TryGetValue(googleId, out var item)
                ? JsonSerializer.Serialize(item, PlanningJson.Options)
                : null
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
