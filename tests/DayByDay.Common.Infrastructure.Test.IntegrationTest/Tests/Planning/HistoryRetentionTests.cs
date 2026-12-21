using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Retention;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

[Collection("planning")]
public sealed class HistoryRetentionTests(PlanningDatabase database)
{
    private static async Task<string> Task(PlanningHarness h, string title) =>
        await h.Tasks.Create(new("@default", title, "", null, false), CancellationToken.None);

    private static async Task<int> Steps(PlanningHarness h, string id)
    {
        var page = await h.Get<IRecordHistoryService>().List("task", id, 0, 100, CancellationToken.None);
        return page.Versions.Length;
    }

    // A step written directly, so that its age and operation are the ones the test needs.
    private static async Task Step(
        PlanningHarness h,
        Guid record,
        int version,
        Guid operation,
        DateTimeOffset created
    )
    {
        await using var db = h.Db();
        db.RecordVersions.Add(
            new RecordVersionEntry
            {
                Id = Guid.NewGuid(),
                UserId = h.User.UserId,
                Kind = "task",
                RecordId = record,
                RecordVersion = version,
                Operation = "update",
                OperationId = operation,
                Source = "web",
                BeforeJson = "{}",
                AfterJson = "{}",
                CreatedUtc = created,
            }
        );
        await db.SaveChangesAsync();
    }

    private static async Task<int> Stored(PlanningHarness h, Guid operation)
    {
        await using var db = h.Db();
        return await db.RecordVersions.CountAsync(row => row.OperationId == operation);
    }

    [PlanningFact]
    public async Task HistoryOlderThanTheWindowIsRemovedAndRecentHistoryStays()
    {
        using var h = new PlanningHarness(database.Source!);
        var old = await Task(h, "Written long ago");
        Assert.Equal(1, await Steps(h, old));

        h.Clock.Advance(HistoryRetention.Window + TimeSpan.FromDays(1));
        var recent = await Task(h, "Written today");

        Assert.Equal(0, await Steps(h, old));
        Assert.Equal(1, await Steps(h, recent));
        // The record itself is never removed, only its history.
        Assert.Equal("Written long ago", (await h.Tasks.Find(old, CancellationToken.None)).Title);
    }

    [PlanningFact]
    public async Task HistoryInsideTheWindowIsKept()
    {
        using var h = new PlanningHarness(database.Source!);
        var id = await Task(h, "Kept");
        h.Clock.Advance(HistoryRetention.Window - TimeSpan.FromDays(1));
        await Task(h, "Another");
        Assert.Equal(1, await Steps(h, id));
    }

    [PlanningFact]
    public async Task AnOperationIsKeptWhileAnyOfItsStepsIsInsideTheWindow()
    {
        using var h = new PlanningHarness(database.Source!);
        await Task(h, "First write starts the clock");
        var operation = Guid.NewGuid();
        var expired = Guid.NewGuid();
        var now = h.Clock.Now;
        // A batch wrote one step on each side of the cutoff (the newer one stays inside it after the clock moves on),
        // and a second operation is entirely older.
        await Step(h, Guid.NewGuid(), 1, operation, now - HistoryRetention.Window - TimeSpan.FromHours(1));
        await Step(h, Guid.NewGuid(), 1, operation, now - HistoryRetention.Window + TimeSpan.FromHours(3));
        await Step(h, Guid.NewGuid(), 1, expired, now - HistoryRetention.Window - TimeSpan.FromDays(40));
        await Step(h, Guid.NewGuid(), 1, expired, now - HistoryRetention.Window - TimeSpan.FromDays(39));

        h.Clock.Advance(HistoryRetention.Interval + TimeSpan.FromMinutes(1));
        await Task(h, "Triggers a sweep");

        Assert.Equal(2, await Stored(h, operation));
        Assert.Equal(0, await Stored(h, expired));
    }

    [PlanningFact]
    public async Task ASweepRunsAtMostOnceAnInterval()
    {
        using var h = new PlanningHarness(database.Source!);
        await Task(h, "First write sweeps");
        var operation = Guid.NewGuid();
        await Step(
            h,
            Guid.NewGuid(),
            1,
            operation,
            h.Clock.Now - HistoryRetention.Window - TimeSpan.FromDays(2)
        );

        h.Clock.Advance(HistoryRetention.Interval - TimeSpan.FromMinutes(1));
        await Task(h, "Inside the interval");
        Assert.Equal(1, await Stored(h, operation));

        h.Clock.Advance(TimeSpan.FromMinutes(2));
        await Task(h, "After the interval");
        Assert.Equal(0, await Stored(h, operation));
    }

    [PlanningFact]
    public async Task AnUndoWithinTheWindowStillWorksAfterASweep()
    {
        using var h = new PlanningHarness(database.Source!);
        var id = await Task(h, "Draft");
        h.Clock.Advance(HistoryRetention.Window - TimeSpan.FromDays(2));
        await h.Patches.Patch(
            id,
            new() { Etag = (await h.Tasks.Find(id, CancellationToken.None)).Etag, Title = "Final" },
            CancellationToken.None
        );
        h.Clock.Advance(TimeSpan.FromDays(1));
        await Task(h, "Sweeps with the first step still inside the window");

        Assert.Equal(2, await Steps(h, id));
        var undone = await h.Get<IRecordHistoryService>().Undo("task", id, null, CancellationToken.None);
        Assert.Equal([id], undone.Restored);
        Assert.Equal("Draft", (await h.Tasks.Find(id, CancellationToken.None)).Title);
    }
}
