using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// A Google import counts against the user's limits. A manual import that would pass one is refused as a whole before
// anything is kept. The ongoing sync never refuses: it skips the new records that no longer fit and shows how many.
[Collection("planning")]
public sealed class ImportLimitTests(PlanningDatabase database)
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static TaskDto Task(string id, string title, string? parent = null) =>
        new(
            id,
            "e1",
            "list-a",
            title,
            "",
            new DateOnly(2026, 12, 21),
            false,
            false,
            parent,
            null,
            null,
            new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
            null,
            []
        );

    private static readonly FakeGoogle Google = new();

    private static RemoteEvent Event(string id, string title, string? series = null, string? rule = null) =>
        new(
            id,
            "g1",
            title,
            "",
            "",
            new(null, new DateTimeOffset(2026, 12, 22, 15, 0, 0, TimeSpan.Zero), "UTC"),
            new(null, new DateTimeOffset(2026, 12, 22, 16, 0, 0, TimeSpan.Zero), "UTC"),
            series,
            series == null
                ? null
                : new(null, new DateTimeOffset(2026, 12, 29, 15, 0, 0, TimeSpan.Zero), "UTC"),
            rule,
            false,
            "default",
            "opaque",
            null,
            "default",
            [],
            [],
            null,
            "https://calendar.example/event?eid=" + id,
            false,
            false,
            null
        );

    private static ImportData Data(TaskDto[]? tasks = null, RemoteEvent[]? events = null) =>
        new([new("list-a", "Personal")], tasks ?? [], events ?? []);

    private static TaskDto[] Tasks(string prefix, int count) =>
        [.. Enumerable.Range(0, count).Select(index => Task($"{prefix}{index}", $"{prefix} task {index}"))];

    private static RemoteEvent[] Events(string prefix, int count) =>
        [.. Enumerable.Range(0, count).Select(index => Event($"{prefix}{index}", $"{prefix} event {index}"))];

    private PlanningHarness With(UserLimits limits, Guid? user = null) =>
        new(database.Source!, user, configure: services => services.AddSingleton(limits));

    private async Task<(int Lists, int Tasks, int Events)> Rows(Guid user)
    {
        await using var db = PlanningDatabase.Context(database.Source!);
        return (
            await db.TaskLists.CountAsync(row => row.UserId == user && row.DeletedUtc == null),
            await db.Tasks.CountAsync(row => row.UserId == user && row.DeletedUtc == null),
            await db.Events.CountAsync(row => row.UserId == user && row.DeletedUtc == null)
        );
    }

    private static TaskCreateRequestDto Own(string title) => new("@default", title, "", null, false);

    [PlanningFact]
    public async Task AManualImportThatWouldPassATaskLimitIsRefusedWholeAndKeepsNothing()
    {
        using var h = With(new UserLimits { Tasks = 3 });
        await h.Tasks.Create(Own("Mine"), None);
        var before = await Rows(h.User.UserId);

        // One task here and three from Google would make four.
        foreach (var dryRun in new[] { true, false })
        {
            var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
                h.Get<ImportStore>().Apply(Google, Data(Tasks("g", 3), Events("e", 1)), dryRun, None)
            );
            Assert.Equal(("task_limit", 409), (refused.Message, refused.Status));
            // Not the list, not the event, not a single task: the import is not partly applied.
            Assert.Equal(before, await Rows(h.User.UserId));
        }

        // Exactly up to the limit is allowed.
        var report = await h.Get<ImportStore>().Apply(Google, Data(Tasks("g", 2)), false, None);
        Assert.Equal(3, report.After.Tasks);
        Assert.Equal(3, (await Rows(h.User.UserId)).Tasks);
    }

    [PlanningFact]
    public async Task AManualImportThatWouldPassAnEventLimitIsRefusedWhole()
    {
        using var h = With(new UserLimits { Events = 2 });
        await h.Calendar.Create(
            new(Guid.NewGuid().ToString("N"), "Mine", "", "UTC", DueDate: new DateOnly(2026, 12, 22)),
            None
        );
        var before = await Rows(h.User.UserId);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Get<ImportStore>().Apply(Google, Data(Tasks("g", 2), Events("e", 2)), false, None)
        );
        Assert.Equal(("event_limit", 409), (refused.Message, refused.Status));
        Assert.Equal(before, await Rows(h.User.UserId));

        // A repeat occurrence of a series does not count, so a series with exceptions is one event.
        var series = new[]
        {
            Event("s1", "Stand-up", rule: "RRULE:FREQ=WEEKLY;BYDAY=MO"),
            Event("s1_20261229T150000Z", "Moved", series: "s1"),
        };
        var report = await h.Get<ImportStore>().Apply(Google, Data(events: series), false, None);
        Assert.Equal(2, report.After.Events);
    }

    [PlanningFact]
    public async Task WithTheLimitsOffAnythingIsImportedAndSynced()
    {
        foreach (var mode in new[] { ImportMode.Manual, ImportMode.Sync })
        {
            using var h = With(new UserLimits { Tasks = 0, Events = 0 });
            var report = await h.Get<ImportStore>()
                .Apply(Google, Data(Tasks("u", 4), Events("u", 3)), false, None, mode);
            Assert.Equal((4, 3), (report.After.Tasks, report.After.Events));
            Assert.Equal(0, report.Skipped);
            Assert.DoesNotContain(report.Notes, note => note.Contains("limit"));
        }
    }

    [PlanningFact]
    public async Task AUserAlreadyOverALimitCanStillImportChangesToWhatTheyHave()
    {
        var user = Guid.NewGuid();
        using (var roomy = With(new UserLimits { Tasks = 0 }, user))
        {
            await roomy.Get<ImportStore>().Apply(Google, Data(Tasks("g", 3)), false, None);
        }
        // The limit was lowered after the user filled it. An import that adds nothing is not refused.
        using var tight = With(new UserLimits { Tasks = 2 }, user);
        var report = await tight.Get<ImportStore>().Apply(Google, Data(Tasks("g", 3)), false, None);
        Assert.Equal(0, report.Created);
        // One new record is refused, because it would add to a count that is already past the limit.
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            tight.Get<ImportStore>().Apply(Google, Data(Tasks("g", 4)), false, None)
        );
        Assert.Equal("task_limit", refused.Message);
    }

    [PlanningFact]
    public async Task TheOngoingSyncSkipsWhatDoesNotFitSaysSoAndKeepsSayingSoUntilThereIsRoom()
    {
        using var h = With(new UserLimits { Tasks = 2 });
        var store = h.Get<ImportStore>();
        var tasks = new[]
        {
            Task("p1", "One"),
            Task("p2", "Two"),
            Task("p3", "Three"),
            // A subtask of a task that does not fit stays out with it.
            Task("c3", "Three, step one", "p3"),
        };

        var first = await store.Apply(Google, Data(tasks), false, None, ImportMode.Sync);
        Assert.Equal(2, (await Rows(h.User.UserId)).Tasks);
        Assert.Equal(2, first.Skipped);
        Assert.Contains(first.Notes, note =>
            note.Contains("2 Google task(s) were not copied") && note.Contains("limit of 2 tasks")
        );
        var status = await store.Status(true, None);
        Assert.Equal((2, 0), (status.OverLimitTasks, status.OverLimitEvents));

        // The next pull has the same answer, so the number does not grow or vanish by itself.
        var second = await store.Apply(Google, Data(tasks), false, None, ImportMode.Sync);
        Assert.Equal(0, second.Created);
        Assert.Equal(2, (await store.Status(true, None)).OverLimitTasks);

        // A deletion makes room for one more. The parent comes in and its subtask still does not fit.
        var gone = (await h.Tasks.List(None)).Tasks.First();
        await h.Tasks.Delete(gone.Id, gone.ListId, gone.Etag, None);
        var third = await store.Apply(Google, Data(tasks), false, None, ImportMode.Sync);
        Assert.Equal(1, third.Created);
        Assert.Equal(1, (await store.Status(true, None)).OverLimitTasks);

        // With the limit raised nothing is left out and the counter goes back to zero.
        using var raised = With(new UserLimits { Tasks = 0 }, h.User.UserId);
        var fourth = await raised.Get<ImportStore>().Apply(Google, Data(tasks), false, None, ImportMode.Sync);
        Assert.Equal(1, fourth.Created);
        Assert.Equal(0, (await raised.Get<ImportStore>().Status(true, None)).OverLimitTasks);
    }

    [PlanningFact]
    public async Task TheOngoingSyncSkipsNewEventsAndTheirOccurrencesWhenFull()
    {
        using var h = With(new UserLimits { Events = 1 });
        var store = h.Get<ImportStore>();
        var events = new[]
        {
            Event("a1", "Fits"),
            Event("s1", "Does not fit", rule: "RRULE:FREQ=WEEKLY;BYDAY=MO"),
            Event("s1_20261229T150000Z", "Its exception", series: "s1"),
        };
        var report = await store.Apply(Google, Data(events: events), false, None, ImportMode.Sync);

        Assert.Equal(1, (await Rows(h.User.UserId)).Events);
        Assert.Equal(2, report.Skipped);
        Assert.Contains(report.Notes, note =>
            note.Contains("2 Google event(s) were not copied") && note.Contains("limit of 1 events")
        );
        Assert.Equal(2, (await store.Status(true, None)).OverLimitEvents);
    }
}
