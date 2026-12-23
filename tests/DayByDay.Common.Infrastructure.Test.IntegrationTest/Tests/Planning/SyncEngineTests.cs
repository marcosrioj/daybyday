using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Controllers;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

[Collection("planning")]
public sealed class SyncEngineTests(PlanningDatabase database)
{
    private static PlanningHarness Start(
        PlanningDatabase database,
        FakeGoogle google,
        SyncOptions? options = null
    ) => new(database.Source!, configure: services =>
        {
            services.AddOnly(google);
            if (options != null)
            {
                services.AddSingleton(options);
            }
        });

    private static async Task<TaskEntry> Task(PlanningHarness h, string title)
    {
        await using var db = h.Db();
        return await db
            .Tasks.AsNoTracking()
            .FirstAsync(row => row.UserId == h.User.UserId && row.Title == title);
    }

    private static async Task Edit(
        PlanningHarness h,
        string title,
        string newTitle,
        string? description = null
    )
    {
        var row = await Task(h, title);
        await h.Patches.Patch(
            row.Id.ToString("D"),
            new TaskPatchDto
            {
                Etag = "v" + row.Version,
                Title = newTitle,
                Description = description,
            },
            default
        );
    }

    private static async Task<SyncQueueEntry?> Queue(PlanningHarness h, Guid id)
    {
        await using var db = h.Db();
        return await db.SyncQueue.AsNoTracking().FirstOrDefaultAsync(row => row.RecordId == id);
    }

    [PlanningFact]
    public async Task ARunThatFindsNoGoogleAccountReadsAndPushesNothing()
    {
        var google = new FakeGoogle { Connected = false };
        using var h = Start(database, google);
        var report = await h.RunSync();
        Assert.False(report.Connected);
        Assert.Empty(google.Calls);
    }

    [PlanningFact]
    public async Task ALocalEditIsPushedOnceAndTheRecordMatchesGoogleAgain()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Water the plants");
        using var h = Start(database, google);
        Assert.Equal(0, (await h.RunSync()).Pushed);
        Assert.Equal(SyncStates.Synced, (await Task(h, "Water the plants")).SyncState);

        await Edit(h, "Water the plants", "Water the garden");
        Assert.Equal(SyncStates.PendingPush, (await Task(h, "Water the garden")).SyncState);

        var report = await h.RunSync();
        Assert.Equal(1, report.Pushed);
        Assert.Equal("Water the garden", google.Tasks["t1"].Title);
        var row = await Task(h, "Water the garden");
        Assert.Equal(SyncStates.Synced, row.SyncState);
        Assert.Equal(google.Tasks["t1"].Etag, row.ExternalEtag);

        // Nothing is left to push, and the next run reads Google and sends nothing.
        google.Calls.Clear();
        Assert.Equal(0, (await h.RunSync()).Pushed);
        Assert.DoesNotContain(google.Calls, call => call.StartsWith("push:"));
    }

    // An undo puts back what the record said, never where it is linked. An older link would push to a copy that has moved
    // on, or make a second one.
    [PlanningFact]
    public async Task AnUndoKeepsTheLinkToTheProvidersCopyAndPushesTheEarlierText()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        var id = await h.Tasks.Create(new("@default", "Before", "", null, false), default);
        // The first version was saved before the task had a copy at the provider.
        await h.RunSync();
        var linked = await Task(h, "Before");
        Assert.NotNull(linked.ExternalId);
        await Edit(h, "Before", "After");
        await h.RunSync();
        var etag = (await Task(h, "After")).ExternalEtag;

        await h.Get<IRecordHistoryService>().Undo("task", id, null, default);
        var undone = await Task(h, "Before");
        Assert.Equal(
            ("google", linked.ExternalId, etag, SyncStates.PendingPush),
            (undone.Provider, undone.ExternalId, undone.ExternalEtag, undone.SyncState)
        );

        var run = await h.RunSync();
        Assert.Equal((1, 0), (run.Pushed, run.Conflicts));
        Assert.Equal("Before", Assert.Single(google.Tasks.Values).Title);
    }

    // Records linked to one account mean nothing to another. After a switch they stay here, are matched again with what
    // the new account holds and are created there when it holds no copy. Nothing is deleted on either side.
    [PlanningFact]
    public async Task ConnectingAnotherAccountMatchesTheRecordsAgainAndDeletesNothing()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Shared");
        google.AddTask("t2", "Only at the first");
        google.AddEvent("e1", "Meeting");
        using var h = Start(database, google);
        await h.RunSync();
        Assert.Equal("t1", (await Task(h, "Shared")).ExternalId);

        var second = new[] { google.Tasks["t1"] };
        google.Tasks.Clear();
        google.Events.Clear();
        google.Subject = "account-2";
        google.AddTask("n1", second[0].Title);

        var run = await h.RunSync();
        Assert.Equal(0, run.Conflicts);
        var shared = await Task(h, "Shared");
        Assert.Equal(
            ("n1", SyncStates.Synced, null),
            (shared.ExternalId, shared.SyncState, shared.DeletedUtc)
        );
        var moved = await Task(h, "Only at the first");
        Assert.Equal((SyncStates.Synced, null), (moved.SyncState, moved.DeletedUtc));
        Assert.NotEqual("t2", moved.ExternalId);
        Assert.Equal("Only at the first", google.Tasks[moved.ExternalId!].Title);
        Assert.Equal("Meeting", Assert.Single(google.Events.Values).ToRemote().Title);
        await using var db = h.Db();
        Assert.Equal(2, await db.Tasks.CountAsync(row => row.UserId == h.User.UserId));
        Assert.Equal(
            "account-2",
            (
                await db.SyncCursors.SingleAsync(row =>
                    row.UserId == h.User.UserId && row.Name == SyncCursorEntry.Account
                )
            ).Value
        );

        // The next run finds everything in place.
        google.Calls.Clear();
        Assert.Equal(0, (await h.RunSync()).Pushed);
        Assert.Empty(google.Calls);
    }

    [PlanningFact]
    public async Task AnEditMadeWhileThePushWasRunningIsKeptAndPushedNext()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "First");
        using var h = Start(database, google);
        await h.RunSync();
        await Edit(h, "First", "Second");
        google.OnPush = _ => Edit(h, "Second", "Third").GetAwaiter().GetResult();

        await h.RunSync();
        Assert.Equal("Second", google.Tasks["t1"].Title);
        var waiting = await Task(h, "Third");
        Assert.Equal(SyncStates.PendingPush, waiting.SyncState);
        Assert.Equal(google.Tasks["t1"].Etag, waiting.ExternalEtag);

        google.OnPush = null;
        await h.RunSync();
        Assert.Equal("Third", google.Tasks["t1"].Title);
        Assert.Equal(SyncStates.Synced, (await Task(h, "Third")).SyncState);
    }

    [PlanningFact]
    public async Task ADeletedRecordIsDeletedInGoogle()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Old errand");
        using var h = Start(database, google);
        await h.RunSync();
        var row = await Task(h, "Old errand");
        await h.Tasks.Delete(row.Id.ToString("D"), "", "v" + row.Version, default);

        await h.RunSync();
        Assert.Empty(google.Tasks);
        Assert.Equal(SyncStates.Synced, (await Task(h, "Old errand")).SyncState);
    }

    private static async Task Move(PlanningHarness h, string title, string list, string? newTitle = null)
    {
        await using var db = h.Db();
        var target = await db.TaskLists.FirstAsync(row => row.UserId == h.User.UserId && row.Title == list);
        var row = await Task(h, title);
        await h.Patches.Patch(
            row.Id.ToString("D"),
            new TaskPatchDto
            {
                Etag = "v" + row.Version,
                ListId = target.Id.ToString("D"),
                Title = newTitle ?? title,
            },
            default
        );
    }

    // Puts a task under another one, or takes it out when no other is named.
    private static async Task Nest(PlanningHarness h, string title, string? parent, string? list = null)
    {
        await using var db = h.Db();
        var row = await Task(h, title);
        var edit = new TaskPatchDto { Etag = "v" + row.Version };
        if (list != null)
        {
            var target = await db.TaskLists.FirstAsync(item =>
                item.UserId == h.User.UserId && item.Title == list
            );
            edit.ListId = target.Id.ToString("D");
        }
        edit.ParentId = parent == null ? null : (await Task(h, parent)).Id.ToString("D");
        await h.Patches.Patch(row.Id.ToString("D"), edit, default);
    }

    // Google moves a task between lists with a request of its own, and does not say whether the subtasks go with it.
    [PlanningFact]
    public async Task ATaskMovedToAnotherListMovesAtTheProviderWithItsSubtasks()
    {
        foreach (var together in new[] { true, false })
        {
            var google = new FakeGoogle { MovesSubtasks = together };
            google.AddTask("t1", "Plan the trip");
            google.Tasks["t2"] = google.AddTask("t2", "Book the flight") with { ParentId = "t1" };
            using var h = Start(database, google);
            await h.RunSync();
            await Move(h, "Plan the trip", "Work", "Plan the trip to Rio");

            var run = await h.RunSync();
            Assert.Equal((2, 0, 0), (run.Pushed, run.Conflicts, run.Retrying));
            Assert.Equal(["t1", "t2"], google.Tasks.Keys.Order());
            Assert.All(google.Tasks.Values, task => Assert.Equal("list-b", task.ListId));
            Assert.Equal("Plan the trip to Rio", google.Tasks["t1"].Title);
            Assert.Equal("t1", google.Tasks["t2"].ParentId);
            var next = await h.RunSync();
            Assert.Equal((0, 0, 0), (next.Pushed, next.Updated, next.Conflicts));
        }
    }

    [PlanningFact]
    public async Task ATaskThatMovedBeforeItWasDeletedIsDeletedWhereTheProviderHasIt()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Plan the trip");
        google.AddTask("t2", "Water the plants", "list-b");
        using var h = Start(database, google);
        await h.RunSync();
        await Move(h, "Plan the trip", "Work");
        var row = await Task(h, "Plan the trip");
        await h.Tasks.Delete(row.Id.ToString("D"), "", "v" + row.Version, default);

        var run = await h.RunSync();
        Assert.Equal((1, 0), (run.Pushed, run.Conflicts));
        Assert.Equal(["t2"], google.Tasks.Keys);
    }

    // The move reached the provider and the edit after it did not. The next run goes on from there.
    [PlanningFact]
    public async Task AFailureAfterAMoveIsNotAConflict()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Plan the trip");
        google.Tasks["t2"] = google.AddTask("t2", "Book the flight") with { ParentId = "t1" };
        using var h = Start(database, google);
        await h.RunSync();
        await Move(h, "Plan the trip", "Work", "Plan the trip to Rio");
        google.OnPush = _ =>
        {
            google.OnPush = null;
            google.Failures.Enqueue(new("provider_busy", 503));
        };

        var run = await h.RunSync();
        Assert.Equal((0, 1), (run.Conflicts, run.Retrying));
        Assert.Equal(("list-b", "Plan the trip"), (google.Tasks["t1"].ListId, google.Tasks["t1"].Title));
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(0, (await h.RunSync()).Conflicts);
        Assert.Equal("Plan the trip to Rio", google.Tasks["t1"].Title);
        Assert.All(google.Tasks.Values, task => Assert.Equal("list-b", task.ListId));
        Assert.Equal(SyncStates.Synced, (await Task(h, "Book the flight")).SyncState);
    }

    // Subtasks are sent while the move of their task waits for the user, and follow it wherever it stays.
    [PlanningFact]
    public async Task SubtasksStayWithATaskWhoseMoveIsAConflict()
    {
        foreach (
            var (keep, list, together) in new[]
            {
                ("mine", "list-b", true),
                ("mine", "list-b", false),
                ("theirs", "list-a", true),
            }
        )
        {
            var google = new FakeGoogle { MovesSubtasks = together };
            google.AddTask("t1", "Plan the trip");
            google.Tasks["t2"] = google.AddTask("t2", "Book the flight") with { ParentId = "t1" };
            using var h = Start(database, google);
            await h.RunSync();
            await Move(h, "Plan the trip", "Work");
            await Edit(h, "Book the flight", "Book the train");
            var parent = await Task(h, "Plan the trip");
            await h.Tasks.Create(
                new(parent.ListId.ToString("D"), "Find a hotel", "", null, false, parent.Id.ToString("D")),
                default
            );
            google.Edit("t1", "Plan the holiday");
            google.Tasks["t3"] = google.AddTask("t3", "Renew the passport") with { ParentId = "t1" };

            var run = await h.RunSync();
            Assert.Equal(1, run.Conflicts);
            Assert.Equal(4, google.Tasks.Count);
            Assert.All(google.Tasks.Values, task => Assert.Equal("list-a", task.ListId));
            Assert.Equal("Book the train", google.Tasks["t2"].Title);

            await h.Sync.Resolve("task", parent.Id.ToString("D"), keep, default);
            for (var count = 0; count < 3; count++)
            {
                Assert.Equal(0, (await h.RunSync()).Conflicts);
            }
            Assert.All(google.Tasks.Values, task => Assert.Equal(list, task.ListId));
            Assert.All(google.Tasks.Values, task =>
                Assert.Equal(task.Id == "t1" ? null : "t1", task.ParentId)
            );
            await using var db = h.Db();
            var rows = await db.Tasks.Where(row => row.UserId == h.User.UserId).ToArrayAsync();
            Assert.Equal(4, rows.Length);
            var kept = await db.TaskLists.SingleAsync(row =>
                row.UserId == h.User.UserId && row.ExternalId == list
            );
            Assert.All(rows, row => Assert.Equal((kept.Id, SyncStates.Synced), (row.ListId, row.SyncState)));
        }
    }

    [PlanningFact]
    public async Task ATaskThatBecomesASubtaskOrStopsBeingOneDoesTheSameAtTheProvider()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Plan the trip");
        google.AddTask("t2", "Book the flight");
        google.Tasks["t3"] = google.AddTask("t3", "Water the plants") with { ParentId = "t1" };
        google.AddTask("t4", "Find a hotel", "list-b");
        using var h = Start(database, google);
        await h.RunSync();
        string[] Moves() => google.Calls.Where(call => call.StartsWith("move:")).Order().ToArray();
        string[] Parents() =>
            google.Tasks.OrderBy(task => task.Key).Select(task => task.Value.ParentId ?? "none").ToArray();

        await Nest(h, "Book the flight", "Plan the trip");
        await Nest(h, "Water the plants", null);
        // One edit can bring a task from another list too.
        await Nest(h, "Find a hotel", "Plan the trip", "Personal");
        var run = await h.RunSync();
        Assert.Equal((3, 0, 0), (run.Pushed, run.Conflicts, run.Retrying));
        Assert.Equal(["move:t2", "move:t3", "move:t4"], Moves());
        Assert.Equal(["none", "t1", "none", "t1"], Parents());
        Assert.All(google.Tasks.Values, task => Assert.Equal("list-a", task.ListId));

        // Nothing is left to send, and another edit of the task leaves it where it is.
        google.Calls.Clear();
        await Edit(h, "Book the flight", "Book the train");
        run = await h.RunSync();
        Assert.Equal((1, 0, 0), (run.Pushed, run.Updated, run.Conflicts));
        Assert.Empty(Moves());

        // An undo goes there as well.
        var history = h.Get<IRecordHistoryService>();
        await history.Undo("task", (await Task(h, "Water the plants")).Id.ToString("D"), null, default);
        Assert.Equal((1, 0), ((run = await h.RunSync()).Pushed, run.Conflicts));
        Assert.Equal(["none", "t1", "t1", "t1"], Parents());
    }

    // The provider deletes the subtasks of a task with it. Those that left it here go out first, also to a task that is new.
    [PlanningFact]
    public async Task ASubtaskThatLeftATaskIsNotDeletedWithItAtTheProvider()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Plan the trip");
        google.Tasks["t2"] = google.AddTask("t2", "Book the flight") with { ParentId = "t1" };
        google.Tasks["t3"] = google.AddTask("t3", "Water the plants") with { ParentId = "t1" };
        google.Tasks["t4"] = google.AddTask("t4", "Find a hotel") with { ParentId = "t1" };
        google.AddTask("t5", "Visit Lisbon");
        using var h = Start(database, google);
        await h.RunSync();
        var home = (await Task(h, "Plan the trip")).ListId.ToString("D");
        await h.Tasks.Create(new(home, "Visit Porto", "", null, false), default);
        await Nest(h, "Book the flight", "Visit Lisbon");
        await Nest(h, "Water the plants", null);
        await Nest(h, "Find a hotel", "Visit Porto");
        var trip = await h.Tasks.Find((await Task(h, "Plan the trip")).Id.ToString("D"), default);
        await h.Tasks.Delete(trip.Id, trip.ListId, trip.Etag, default);

        var run = await h.RunSync();
        Assert.Equal((5, 0), (run.Pushed, run.Conflicts));
        var porto = (await Task(h, "Visit Porto")).ExternalId;
        Assert.DoesNotContain("t1", google.Tasks.Keys);
        Assert.Equal(
            ("t5", null, porto),
            (google.Tasks["t2"].ParentId, google.Tasks["t3"].ParentId, google.Tasks["t4"].ParentId)
        );
        Assert.False(await h.SyncDue());
    }

    // The provider still has the subtask under the task when that one goes to another list, and may take it along.
    [PlanningFact]
    public async Task ASubtaskThatLeftAMovedTaskIsFoundWhereTheProviderPutIt()
    {
        foreach (var together in new[] { true, false })
        {
            var google = new FakeGoogle { MovesSubtasks = together };
            google.AddTask("t1", "Plan the trip");
            google.Tasks["t2"] = google.AddTask("t2", "Book the flight") with { ParentId = "t1" };
            using var h = Start(database, google);
            await h.RunSync();
            await Move(h, "Plan the trip", "Work");
            h.Clock.Advance(TimeSpan.FromSeconds(1));
            await Nest(h, "Book the flight", null);
            var run = await h.RunSync();
            Assert.Equal((2, 0), (run.Pushed, run.Conflicts));
            Assert.Equal(("list-b", null), (google.Tasks["t2"].ListId, google.Tasks["t2"].ParentId));
            run = await h.RunSync();
            Assert.Equal((0, 0, 0), (run.Pushed, run.Updated, run.Conflicts));
        }
    }

    // Such as a task under one that repeats there, which this app cannot know.
    [PlanningFact]
    public async Task ATaskThatTheProviderKeepsOutOfAnotherOneIsAConflict()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Plan the trip");
        google.AddTask("t2", "Book the flight");
        using var h = Start(database, google);
        await h.RunSync();
        await Nest(h, "Book the flight", "Plan the trip");
        google.Failures.Enqueue(new("invalid_task"));
        await h.RunSync();
        var conflict = Assert.Single(await h.SyncConflicts());
        Assert.Equal("invalid_task", conflict.Reason);
        Assert.Equal(JsonValueKind.String, conflict.Local!.Value.GetProperty("parentId").ValueKind);
        Assert.Equal(JsonValueKind.Null, conflict.Remote!.Value.GetProperty("parentId").ValueKind);

        await h.Sync.Resolve(SyncQueues.Task, conflict.Id, "theirs", default);
        await h.RunSync();
        Assert.Null((await Task(h, "Book the flight")).ParentId);
        Assert.Equal(["move:t2"], google.Calls);
        Assert.Empty(await h.SyncConflicts());
    }

    // Another app can have nested tasks deeper than this one does, and the provider can name a task that was not copied.
    [PlanningFact]
    public async Task AnEditOfTheTextLeavesATaskWhereTheProviderHasIt()
    {
        var google = new FakeGoogle();
        google.Tasks["t1"] = google.AddTask("t1", "Print the ticket") with { ParentId = "t2" };
        google.Tasks["t2"] = google.AddTask("t2", "Book the flight") with { ParentId = "t3" };
        google.AddTask("t3", "Plan the trip");
        google.Tasks["t4"] = google.AddTask("t4", "Find a hotel") with { ParentId = "elsewhere" };
        using var h = Start(database, google);
        await h.RunSync();
        Assert.Equal((await Task(h, "Book the flight")).Id, (await Task(h, "Print the ticket")).ParentId);
        Assert.Null((await Task(h, "Find a hotel")).ParentId);

        await Edit(h, "Print the ticket", "Print the tickets");
        await Edit(h, "Find a hotel", "Find a hostel");
        var run = await h.RunSync();
        Assert.Equal((2, 0), (run.Pushed, run.Conflicts));
        Assert.DoesNotContain(google.Calls, call => call.StartsWith("move:"));
        Assert.Equal(("Print the tickets", "t2"), (google.Tasks["t1"].Title, google.Tasks["t1"].ParentId));
        Assert.Equal(("Find a hostel", "elsewhere"), (google.Tasks["t4"].Title, google.Tasks["t4"].ParentId));

        // What the user changes here still goes there.
        await Nest(h, "Print the tickets", null);
        await Nest(h, "Find a hostel", "Plan the trip");
        Assert.Equal(2, (await h.RunSync()).Pushed);
        Assert.Equal((null, "t3"), (google.Tasks["t1"].ParentId, google.Tasks["t4"].ParentId));
    }

    // What a task needs at the provider may be new here, and the provider may refuse it. The task waits for the user's
    // choice and does not keep the worker busy meanwhile.
    [PlanningFact]
    public async Task ATaskWaitsUntilTheProviderHoldsItsListAndTheTaskItIsUnder()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Book the flight");
        google.AddTask("t2", "Water the plants");
        using var h = Start(database, google);
        await h.RunSync();
        var home = (await Task(h, "Book the flight")).ListId.ToString("D");
        var above = await h.Tasks.Create(new(home, "Plan the trip", "", null, false), default);
        await Nest(h, "Book the flight", "Plan the trip");
        google.Failures.Enqueue(new("invalid_task"));
        Assert.Equal((0, 1), ((await h.RunSync()).Pushed, (await h.SyncConflicts()).Length));
        Assert.Null(google.Tasks["t1"].ParentId);
        Assert.False(await h.SyncDue());

        // It goes in the run that creates what it waited for.
        await h.Sync.Resolve(SyncQueues.Task, above, "mine", default);
        Assert.True(await h.SyncDue());
        Assert.Equal(2, (await h.RunSync()).Pushed);
        Assert.Equal((await Task(h, "Plan the trip")).ExternalId, google.Tasks["t1"].ParentId);
        Assert.False(await h.SyncDue());

        var list = await h.Get<ITaskListService>().Create("Garden", default);
        await Move(h, "Water the plants", "Garden");
        google.Failures.Enqueue(new("provider_denied"));
        Assert.Equal((0, 1), ((await h.RunSync()).Pushed, (await h.SyncConflicts()).Length));
        Assert.False(await h.SyncDue());
        await h.Sync.Resolve(SyncQueues.List, list, "mine", default);
        Assert.True(await h.SyncDue());
        Assert.Equal(2, (await h.RunSync()).Pushed);
        Assert.Equal("Garden", google.Lists[google.Tasks["t2"].ListId]);
        Assert.False(await h.SyncDue());
    }

    [PlanningFact]
    public async Task TheTasksOfADeletedListMoveBeforeTheListIsDeletedAtTheProvider()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Plan the trip", "list-b");
        google.AddTask("t2", "Water the plants");
        using var h = Start(database, google);
        await h.RunSync();
        await using (var db = h.Db())
        {
            var lists = await db
                .TaskLists.Where(row => row.UserId == h.User.UserId)
                .ToDictionaryAsync(row => row.Title, row => row.Id.ToString("D"));
            await h.Get<ITaskListService>().Delete(lists["Work"], lists["Personal"], false, default);
        }

        var run = await h.RunSync();
        Assert.Equal((2, 0), (run.Pushed, run.Conflicts));
        Assert.Equal(["list-a"], google.Lists.Keys);
        Assert.All(google.Tasks.Values, task => Assert.Equal("list-a", task.ListId));
        Assert.Equal(2, google.Tasks.Count);
    }

    [PlanningFact]
    public async Task AFailedPushWaitsWithExponentialBackoffAndIsNeverDropped()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Errand");
        using var h = Start(database, google);
        await h.RunSync();
        await Edit(h, "Errand", "Errand, edited");
        var id = (await Task(h, "Errand, edited")).Id;
        google.Failures.Enqueue(new("provider_unavailable", 502));
        google.Failures.Enqueue(new("provider_busy", 503));

        var first = await h.RunSync();
        Assert.Equal(1, first.Retrying);
        var entry = (await Queue(h, id))!;
        Assert.Equal((1, "provider_unavailable"), (entry.Attempts, entry.LastError));
        Assert.Equal(h.Clock.Now + TimeSpan.FromSeconds(30), entry.NextAttemptUtc);
        Assert.Equal(SyncStates.PendingPush, (await Task(h, "Errand, edited")).SyncState);

        // Not due yet: the run reads Google and does not push.
        google.Calls.Clear();
        h.Clock.Advance(TimeSpan.FromSeconds(29));
        await h.RunSync();
        Assert.DoesNotContain(google.Calls, call => call.StartsWith("push:"));

        h.Clock.Advance(TimeSpan.FromSeconds(2));
        await h.RunSync();
        entry = (await Queue(h, id))!;
        Assert.Equal((2, "provider_busy"), (entry.Attempts, entry.LastError));
        Assert.Equal(h.Clock.Now + TimeSpan.FromSeconds(60), entry.NextAttemptUtc);

        h.Clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(1, (await h.RunSync()).Pushed);
        Assert.Null(await Queue(h, id));
        Assert.Equal("Errand, edited", google.Tasks["t1"].Title);
    }

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(5, 480)]
    [InlineData(10, 15360)]
    [InlineData(40, 21600)]
    public void TheBackoffDoublesFromHalfAMinuteAndStopsAtSixHours(int attempts, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), SyncRules.Backoff(attempts));

    [PlanningFact]
    public async Task ARecordChangedOnBothSidesIsNeverOverwrittenAndShowsBothVersions()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Report");
        using var h = Start(database, google);
        await h.RunSync();
        await Edit(h, "Report", "Report, mine");
        google.Edit("t1", "Report, Google's");

        var run = await h.RunSync();
        Assert.Equal(1, run.Conflicts);
        Assert.Equal(0, run.Pushed);
        var row = await Task(h, "Report, mine");
        Assert.Equal(SyncStates.Conflict, row.SyncState);
        Assert.Equal("Report, Google's", google.Tasks["t1"].Title);

        var conflict = Assert.Single((await h.SyncConflicts()));
        Assert.Equal(
            ("task", row.Id.ToString("D"), SyncQueues.BothSides),
            (conflict.Kind, conflict.Id, conflict.Reason)
        );
        Assert.Equal("Report, mine", conflict.Local!.Value.GetProperty("title").GetString());
        Assert.Equal("Report, Google's", conflict.Remote!.Value.GetProperty("title").GetString());

        // Later runs leave it alone, and a further local edit keeps the state.
        await h.RunSync();
        Assert.Equal(SyncStates.Conflict, (await Task(h, "Report, mine")).SyncState);
        Assert.Equal("Report, Google's", google.Tasks["t1"].Title);
        var status = await h.Get<IPlanningSyncService>().Status(default);
        Assert.Equal(1, status.Conflict);
    }

    [PlanningFact]
    public async Task KeepingMineAfterAConflictPushesTheLocalVersion()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Report");
        using var h = Start(database, google);
        await h.RunSync();
        await Edit(h, "Report", "Report, mine");
        google.Edit("t1", "Report, Google's");
        await h.RunSync();
        var id = (await Task(h, "Report, mine")).Id.ToString("D");

        Assert.True(await h.Sync.Resolve("task", id, "mine", default));
        Assert.Empty(await h.SyncConflicts());
        await h.RunSync();

        Assert.Equal("Report, mine", google.Tasks["t1"].Title);
        Assert.Equal(SyncStates.Synced, (await Task(h, "Report, mine")).SyncState);
    }

    [PlanningFact]
    public async Task KeepingGooglesVersionReplacesTheRecordAndLeavesTheLocalOneInItsHistory()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Report", description: "Original text");
        using var h = Start(database, google);
        await h.RunSync();
        await Edit(h, "Report", "Report, mine", "My longer notes");
        google.Edit("t1", "Report, Google's");
        await h.RunSync();
        var id = (await Task(h, "Report, mine")).Id.ToString("D");

        Assert.True(await h.Sync.Resolve("task", id, "theirs", default));
        await h.RunSync();

        var row = await Task(h, "Report, Google's");
        Assert.Equal(SyncStates.Synced, row.SyncState);
        Assert.Equal("Original text", row.Description);
        var steps = await h.Get<IRecordHistoryService>().List("task", id, 0, 20, default);
        Assert.Contains(steps.Versions, step => step.Operation == "sync");

        // The local version comes back with an undo.
        await h.Get<IRecordHistoryService>().Undo("task", id, null, default);
        var back = await Task(h, "Report, mine");
        Assert.Equal("My longer notes", back.Description);
    }

    [PlanningFact]
    public async Task ARecordThatGoogleDeletedIsAConflictAndEitherChoiceIsSafe()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Gone");
        google.AddTask("t2", "Also gone");
        using var h = Start(database, google);
        await h.RunSync();
        await Edit(h, "Gone", "Gone, edited");
        await Edit(h, "Also gone", "Also gone, edited");
        google.Tasks.Clear();

        var run = await h.RunSync();
        Assert.Equal(2, run.Conflicts);
        var conflicts = await h.SyncConflicts();
        Assert.All(conflicts, item => Assert.Null(item.Remote));
        Assert.All(conflicts, item => Assert.Equal("task_missing", item.Reason));

        var mine = (await Task(h, "Gone, edited")).Id.ToString("D");
        var theirs = (await Task(h, "Also gone, edited")).Id.ToString("D");
        await h.Sync.Resolve("task", mine, "mine", default);
        await h.Sync.Resolve("task", theirs, "theirs", default);

        // Mine keeps the record with no Google link, which a run creates again. Google's removes it here.
        var kept = await Task(h, "Gone, edited");
        Assert.Equal((SyncStates.LocalOnly, null), (kept.SyncState, kept.ExternalEtag));
        Assert.NotNull((await Task(h, "Also gone, edited")).DeletedUtc);
        Assert.Equal(1, (await h.RunSync()).Pushed);
        var again = await Task(h, "Gone, edited");
        Assert.Equal(SyncStates.Synced, again.SyncState);
        Assert.Equal("Gone, edited", google.Tasks[again.ExternalId!].Title);
        Assert.Single(google.Tasks);
    }

    [PlanningFact]
    public async Task ResolvingNeedsAKnownChoiceAndAnExistingConflict()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        var bad = await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Sync.Resolve("task", Guid.NewGuid().ToString("D"), "both", default)
        );
        Assert.Equal("invalid_sync_resolution", bad.Message);
        var none = await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Sync.Resolve("task", Guid.NewGuid().ToString("D"), "mine", default)
        );
        Assert.Equal(("sync_conflict_missing", 404), (none.Message, none.Status));
    }

    [PlanningFact]
    public async Task ALongDescriptionIsPushedShortenedAndTheFullTextStaysHere()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Essay");
        using var h = Start(database, google);
        await h.RunSync();
        var text = string.Concat(Enumerable.Repeat("0123456789", 900));
        await Edit(h, "Essay", "Essay", text);

        var run = await h.RunSync();
        Assert.Equal((1, 1), (run.Pushed, run.Truncated));
        Assert.Equal(8192, google.Tasks["t1"].Description.Length);
        var row = await Task(h, "Essay");
        Assert.Equal((text, true), (row.Description, row.PushTruncated));
        Assert.Equal(1, (await h.Get<IPlanningSyncService>().Status(default)).Truncated);

        // A change made in Google afterwards does not replace the full text with the shortened one.
        google.Edit("t1", "Essay, retitled");
        await h.RunSync();
        var after = await Task(h, "Essay, retitled");
        Assert.Equal((text, true), (after.Description, after.PushTruncated));

        // An edit of the description in Google replaces it, because that text is no longer the shortened copy.
        google.Edit("t1", "Essay, retitled", "Rewritten in Google");
        await h.RunSync();
        var rewritten = await Task(h, "Essay, retitled");
        Assert.Equal(("Rewritten in Google", false), (rewritten.Description, rewritten.PushTruncated));
    }

    [Fact]
    public void ShorteningNeverSplitsASurrogatePair()
    {
        var text = new string('a', 8191) + "😀😀";
        var shortened = SyncQueues.Shorten(text, 8192, out var truncated);
        Assert.True(truncated);
        Assert.Equal(8191, shortened.Length);
        Assert.Equal("short", SyncQueues.Shorten("short", 8192, out var no));
        Assert.False(no);
    }

    [PlanningFact]
    public async Task AnEventEditIsPushedAndAConflictingOneIsKept()
    {
        var google = new FakeGoogle();
        google.AddEvent("e1", "Dentist");
        google.AddEvent("e2", "Haircut");
        using var h = Start(database, google);
        await h.RunSync();
        EventEntry Row(string title)
        {
            using var db = h.Db();
            return db.Events.AsNoTracking().First(row => row.UserId == h.User.UserId && row.Title == title);
        }
        var dentist = Row("Dentist");
        var haircut = Row("Haircut");
        await h.Calendar.Update(
            dentist.Id.ToString("D"),
            new(
                "v" + dentist.Version,
                dentist.Id.ToString("D"),
                "Dentist, moved",
                "",
                "UTC",
                DateOnly.FromDateTime(dentist.StartUtc!.Value.UtcDateTime),
                null,
                dentist.StartUtc,
                dentist.EndUtc
            ),
            default
        );
        await h.Calendar.Update(
            haircut.Id.ToString("D"),
            new(
                "v" + haircut.Version,
                haircut.Id.ToString("D"),
                "Haircut, moved",
                "",
                "UTC",
                DateOnly.FromDateTime(haircut.StartUtc!.Value.UtcDateTime),
                null,
                haircut.StartUtc,
                haircut.EndUtc
            ),
            default
        );
        google.Events["e2"] = google.Events["e2"] with
        {
            Summary = "Haircut, Google's",
            Etag = google.NextEtag(),
        };

        var run = await h.RunSync();
        Assert.Equal((1, 1), (run.Pushed, run.Conflicts));
        Assert.Equal("Dentist, moved", google.Events["e1"].Summary);
        Assert.Equal(SyncStates.Synced, Row("Dentist, moved").SyncState);
        Assert.Equal(SyncStates.Conflict, Row("Haircut, moved").SyncState);
        Assert.Equal("Haircut, Google's", google.Events["e2"].Summary);
    }

    [PlanningFact]
    public async Task AListRenameAndANewListArePushed()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "In a list", "list-b");
        using var h = Start(database, google);
        await h.RunSync();
        var lists = h.Get<ITaskListService>();
        Guid Id(string title)
        {
            using var db = h.Db();
            return db.TaskLists.First(row => row.UserId == h.User.UserId && row.Title == title).Id;
        }
        await lists.Rename(Id("Work").ToString("D"), "Office", default);
        await lists.Create("Local only", default);

        var run = await h.RunSync();
        Assert.Equal(2, run.Pushed);
        Assert.Equal("Office", google.Lists["list-b"]);
        Assert.Contains("Local only", google.Lists.Values);
        Assert.Equal(["list:Local only"], google.Created);
    }

    [PlanningFact]
    public async Task ASignInThatExpiresMidRunLeavesTheRestWaiting()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "One");
        google.AddTask("t2", "Two");
        using var h = Start(database, google);
        await h.RunSync();
        await Edit(h, "One", "One, edited");
        await Edit(h, "Two", "Two, edited");
        google.Failures.Enqueue(new("provider_reconnect", 503));

        var run = await h.RunSync();
        Assert.Equal(0, run.Pushed);
        Assert.Contains(run.Notes, note => note.Contains("sign in again"));
        Assert.Equal(2, (await h.Get<IPlanningSyncService>().Status(default)).PendingPush);
        Assert.Equal(2, (await h.RunSync()).Pushed);
    }

    [PlanningFact]
    public async Task APermanentRefusalBecomesAConflictInsteadOfRetryingForever()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Assigned elsewhere");
        using var h = Start(database, google);
        await h.RunSync();
        await Edit(h, "Assigned elsewhere", "Assigned elsewhere, edited");
        google.Failures.Enqueue(new("task_read_only"));

        var run = await h.RunSync();
        Assert.Equal((0, 1), (run.Retrying, run.Conflicts));
        var conflict = Assert.Single(await h.SyncConflicts());
        Assert.Equal("task_read_only", conflict.Reason);
        Assert.NotNull(conflict.Remote);
    }

    [PlanningFact]
    public async Task AWatchChannelIsCreatedWithAHashedSecretRenewedAndUsedToAskForAPull()
    {
        var google = new FakeGoogle();
        using var h = Start(
            database,
            google,
            new SyncOptions { WebhookUrl = "https://sync.example.test/api/planning/sync/notify" }
        );
        await h.RunSync();
        var (channel, address, token) = Assert.Single(google.Watches);
        Assert.Equal("https://sync.example.test/api/planning/sync/notify", address);
        await using (var db = h.Db())
        {
            var stored = await db.SyncChannels.AsNoTracking().SingleAsync();
            Assert.Equal(channel, stored.Id);
            Assert.Equal(SyncRules.TokenHash(token), stored.TokenHash);
            Assert.DoesNotContain(token, stored.TokenHash);
        }

        // Nothing is due right after a run, a notification makes a pull due and a wrong token changes nothing.
        Assert.False(await h.SyncDue());
        Assert.False(await h.Sync.Notify(channel, "wrong", "exists", default));
        Assert.False(await h.Sync.Notify(Guid.NewGuid(), token, "exists", default));
        Assert.False(await h.SyncDue());
        h.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.True(await h.Sync.Notify(channel, token, "sync", default));
        Assert.False(await h.SyncDue());
        Assert.True(await h.Sync.Notify(channel, token, "exists", default));
        Assert.True(await h.SyncDue());
        await h.RunSync();
        Assert.False(await h.SyncDue());

        // A channel is renewed a day before it ends, and the old one is stopped.
        h.Clock.Advance(TimeSpan.FromDays(6) + TimeSpan.FromHours(2));
        google.ChannelEnds = h.Clock.Now + TimeSpan.FromDays(7);
        await h.RunSync();
        Assert.Equal(2, google.Watches.Count);
        Assert.Equal([channel], google.Stopped);
        await using var after = h.Db();
        Assert.Single(await after.SyncChannels.ToArrayAsync());
    }

    [PlanningFact]
    public async Task APullIsDueAfterThePollIntervalAndWhenAPushIsWaiting()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Poll");
        using var h = Start(database, google, new SyncOptions { PollInterval = TimeSpan.FromMinutes(10) });
        Assert.True(await h.SyncDue());
        await h.RunSync();
        Assert.False(await h.SyncDue());
        h.Clock.Advance(TimeSpan.FromMinutes(9));
        Assert.False(await h.SyncDue());
        await Edit(h, "Poll", "Poll, edited");
        Assert.True(await h.SyncDue());
        await h.RunSync();
        h.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.True(await h.SyncDue());
    }

    [PlanningFact]
    public async Task APullOfARecordThatWaitedToBePulledTakesGoogleSCopyAndKeepsTheOldOneInHistory()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Before restore");
        using var h = Start(database, google);
        await h.RunSync();
        await using (var db = h.Db())
        {
            // What a restore leaves behind: every record that matched Google waits to be compared with it.
            await db.Tasks.ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.SyncState, SyncStates.PendingPull)
            );
        }
        var id = (await Task(h, "Before restore")).Id.ToString("D");

        // Google did not change: the record just matches again, and nothing is written to its history.
        await h.RunSync();
        Assert.Equal(SyncStates.Synced, (await Task(h, "Before restore")).SyncState);

        await using (var db = h.Db())
        {
            await db.Tasks.ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.SyncState, SyncStates.PendingPull)
            );
        }
        google.Edit("t1", "Changed while the backup was old");
        await h.RunSync();
        Assert.Equal(SyncStates.Synced, (await Task(h, "Changed while the backup was old")).SyncState);
        var steps = await h.Get<IRecordHistoryService>().List("task", id, 0, 20, default);
        Assert.Single(steps.Versions, step => step.Operation == "sync");
    }

    [PlanningFact]
    public async Task TheNotificationRouteReadsGooglesHeadersAndRefusesAnythingElse()
    {
        var google = new FakeGoogle();
        using var h = Start(
            database,
            google,
            new SyncOptions { WebhookUrl = "https://sync.example.test/api/planning/sync/notify" }
        );
        await h.RunSync();
        var (channel, _, token) = Assert.Single(google.Watches);
        SyncController Controller(string? id, string? secret, string state = "exists")
        {
            var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
            if (id != null)
            {
                context.Request.Headers["X-Goog-Channel-ID"] = id;
            }
            if (secret != null)
            {
                context.Request.Headers["X-Goog-Channel-Token"] = secret;
            }
            context.Request.Headers["X-Goog-Resource-State"] = state;
            return new(h.Get<IPlanningSyncService>()) { ControllerContext = new() { HttpContext = context } };
        }

        Assert.True(await Controller(channel.ToString("D"), token).Notify(default));
        foreach (
            var bad in new[]
            {
                Controller(null, token),
                Controller("not-a-guid", token),
                Controller(channel.ToString("D"), null),
                Controller(channel.ToString("D"), "wrong"),
            }
        )
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() => bad.Notify(default));
            Assert.Equal(("invalid_sync_channel", 401), (error.Message, error.Status));
        }
    }
}
