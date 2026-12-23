using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

[Collection("planning")]
public sealed class LocalHistoryTests(PlanningDatabase database)
{
    private static async Task<TaskDto> Make(PlanningHarness h, string title = "Draft report") =>
        await h.Tasks.Find(
            await h.Tasks.Create(new("@default", title, "First version", null, false), default),
            default
        );

    private static IRecordHistoryService History(PlanningHarness h) => h.Get<IRecordHistoryService>();

    [PlanningFact]
    public async Task EveryWriteAddsAStepAndUndoRestoresTheEarlierState()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Patches.Patch(
            task.Id,
            new TaskPatchDto
            {
                Etag = task.Etag,
                Title = "Final report",
                Priority = 2,
            },
            default
        );

        var page = await History(h).List("task", task.Id, 0, 20, default);
        Assert.Equal(2, page.Versions.Length);
        Assert.Equal(["priority", "title"], page.Versions[0].Fields.Order());
        Assert.Contains(page.Versions[0].Source, new[] { "mcp", "web", "system" });
        Assert.All(page.Versions, step => Assert.False(step.Undone));

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        var undone = await History(h).Undo("task", task.Id, null, default);
        Assert.Equal([task.Id], undone.Restored);
        var current = await h.Tasks.Find(task.Id, default);
        Assert.Equal("Draft report", current.Title);
        Assert.Equal(0, current.Priority);
        Assert.Equal("v3", current.Etag);
        Assert.Single((await History(h).List("task", task.Id, 0, 20, default)).Versions, step => step.Undone);
    }

    [PlanningFact]
    public async Task UndoingTheUndoRestoresTheEditAgain()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Patches.Patch(task.Id, new TaskPatchDto { Etag = task.Etag, Title = "Renamed" }, default);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await History(h).Undo("task", task.Id, null, default);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await History(h).Undo("task", task.Id, null, default);
        Assert.Equal("Renamed", (await h.Tasks.Find(task.Id, default)).Title);
    }

    [PlanningFact]
    public async Task AnEarlierOperationCanBeUndoneOnceTheLaterOneIsUndone()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Patches.Patch(task.Id, new TaskPatchDto { Etag = task.Etag, Title = "First edit" }, default);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        var first = await h.Tasks.Find(task.Id, default);
        await h.Patches.Patch(task.Id, new TaskPatchDto { Etag = first.Etag, Priority = 3 }, default);

        var steps = (await History(h).List("task", task.Id, 0, 20, default)).Versions;
        var firstEdit = steps
            .Single(step => step.Fields.Contains("title") && step.Operation == "update")
            .OperationId;
        var secondEdit = steps.Single(step => step.Fields.Contains("priority")).OperationId;

        // The first edit cannot be undone while the second still stands on top of it.
        var blocked = await Assert.ThrowsAsync<ApiErrorException>(() =>
            History(h).Undo("task", task.Id, firstEdit, default)
        );
        Assert.Equal(409, blocked.Status);
        Assert.Equal("First edit", (await h.Tasks.Find(task.Id, default)).Title);

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await History(h).Undo("task", task.Id, secondEdit, default);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await History(h).Undo("task", task.Id, firstEdit, default);
        var current = await h.Tasks.Find(task.Id, default);
        Assert.Equal("Draft report", current.Title);
        Assert.Equal(0, current.Priority);
    }

    [PlanningFact]
    public async Task UndoOfACreateDeletesTheRecordAndUndoOfADeleteRestoresIt()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await History(h).Undo("task", task.Id, null, default);
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() => h.Tasks.Find(task.Id, default));
        Assert.Equal(404, missing.Status);

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await History(h).Undo("task", task.Id, null, default);
        Assert.Equal("Draft report", (await h.Tasks.Find(task.Id, default)).Title);

        var current = await h.Tasks.Find(task.Id, default);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Tasks.Delete(task.Id, current.ListId, current.Etag, default);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await History(h).Undo("task", task.Id, null, default);
        Assert.Equal("Draft report", (await h.Tasks.Find(task.Id, default)).Title);
    }

    [PlanningFact]
    public async Task ABatchIsOneOperationAndUndoReversesAllItsRecords()
    {
        using var h = new PlanningHarness(database.Source!);
        var a = await Make(h, "Alpha");
        var b = await Make(h, "Beta");
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        var results = await h.Patches.PatchBatch(
            [
                new(a.Id, new TaskPatchDto { Etag = a.Etag, Title = "Alpha 2" }),
                new(b.Id, new TaskPatchDto { Etag = b.Etag, Title = "Beta 2" }),
            ],
            default
        );
        Assert.All(results, result => Assert.True(result.Ok));

        var steps = (await History(h).List("task", null, 0, 50, default))
            .Versions.Where(step => step.Version == 2)
            .ToArray();
        Assert.Equal(2, steps.Length);
        Assert.Single(steps.Select(step => step.OperationId).Distinct());

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        var undone = await History(h).Undo(null, null, null, default);
        Assert.Equal(2, undone.Restored.Length);
        Assert.Equal("Alpha", (await h.Tasks.Find(a.Id, default)).Title);
        Assert.Equal("Beta", (await h.Tasks.Find(b.Id, default)).Title);
    }

    [PlanningFact]
    public async Task ABatchThatChangesOneRecordTwiceIsUndoneAsAWhole()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        var results = await h.Patches.PatchBatch(
            [
                new(task.Id, new TaskPatchDto { Etag = task.Etag, Title = "Second title" }),
                new(task.Id, new TaskPatchDto { Etag = "v2", Priority = 3 }),
            ],
            default
        );
        Assert.All(results, result => Assert.True(result.Ok));

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await History(h).Undo(null, null, null, default);

        var current = await h.Tasks.Find(task.Id, default);
        Assert.Equal(("Draft report", 0), (current.Title, current.Priority));
    }

    [PlanningFact]
    public async Task ABatchDeleteIsOneOperationAndOneUndoBringsEveryTaskBack()
    {
        using var h = new PlanningHarness(database.Source!);
        var plain = await Make(h, "Plain");
        var changed = await Make(h, "Changed");
        var parent = await Make(h, "Parent");
        async Task<TaskDto> Child(string title) =>
            await h.Tasks.Find(
                await h.Tasks.Create(
                    new(parent.ListId, title, "", null, false, ParentId: parent.Id),
                    default
                ),
                default
            );
        var first = await Child("First step");
        var second = await Child("Second step");
        await h.Get<IAttachmentService>().Add("task", plain.Id, new("a.txt", Text: "Notes"), default);
        h.Clock.Advance(TimeSpan.FromMinutes(1));

        // The second step comes after its parent, which already took it along.
        var results = await h.Tasks.DeleteBatch(
            [
                new(plain.Id, plain.ListId, plain.Etag),
                new(changed.Id, changed.ListId, "v9"),
                new(first.Id, first.ListId, first.Etag),
                new(parent.Id, parent.ListId, parent.Etag),
                new(second.Id, second.ListId, second.Etag),
                new(plain.Id, plain.ListId, plain.Etag),
            ],
            default
        );
        Assert.Equal([true, false, true, true, true, true], results.Select(result => result.Ok));
        Assert.Equal(Enumerable.Range(0, 6), results.Select(result => result.Index));
        Assert.Equal("ETAG_CONFLICT", results[1].Error!.Code);
        Assert.Equal([changed.Id], (await h.Tasks.List(default)).Tasks.Select(task => task.Id));

        var steps = (await History(h).List("task", null, 0, 50, default))
            .Versions.Where(step => step.Operation == "delete")
            .ToArray();
        Assert.Equal(4, steps.Length);
        Assert.Single(steps.Select(step => step.OperationId).Distinct());

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        var undone = await History(h).Undo(null, null, null, default);
        Assert.Equal(4, undone.Restored.Length);
        var tasks = (await h.Tasks.List(default)).Tasks;
        Assert.Equal(5, tasks.Length);
        Assert.Equal(2, tasks.Count(task => task.ParentId == parent.Id));
        Assert.Equal(1, tasks.Single(task => task.Id == plain.Id).AttachmentCount);
    }

    [PlanningFact]
    public async Task ATaskThatWasDeletedEarlierIsStillMissingForALaterBatch()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        await h.Tasks.Delete(task.Id, task.ListId, task.Etag, default);
        var result = Assert.Single(
            await h.Tasks.DeleteBatch([new(task.Id, task.ListId, task.Etag)], default)
        );
        Assert.Equal("TASK_NOT_FOUND", result.Error!.Code);
        await Assert.ThrowsAsync<ApiErrorException>(() => h.Tasks.DeleteBatch([], default));
    }

    [PlanningFact]
    public async Task UndoFailsUntouchedWhenARecordChangedAfterTheOperation()
    {
        using var h = new PlanningHarness(database.Source!);
        var a = await Make(h, "Alpha");
        var b = await Make(h, "Beta");
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Patches.PatchBatch(
            [
                new(a.Id, new TaskPatchDto { Etag = a.Etag, Title = "Alpha 2" }),
                new(b.Id, new TaskPatchDto { Etag = b.Etag, Title = "Beta 2" }),
            ],
            default
        );
        var operation = (await History(h).List("task", a.Id, 0, 5, default)).Versions[0].OperationId;
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        var latest = await h.Tasks.Find(a.Id, default);
        await h.Patches.Patch(a.Id, new TaskPatchDto { Etag = latest.Etag, Title = "Alpha 3" }, default);

        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            History(h).Undo(null, null, operation, default)
        );
        Assert.Equal(409, error.Status);
        Assert.Equal("Beta 2", (await h.Tasks.Find(b.Id, default)).Title);
        Assert.Equal("Alpha 3", (await h.Tasks.Find(a.Id, default)).Title);
    }

    [PlanningFact]
    public async Task ChecklistChangesUndoWithTheTask()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var items = h.Get<ITaskChecklistService>();
        await items.Add(task.Id, null, new("Step one"), default);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await History(h).Undo("task", task.Id, null, default);
        Assert.Equal(0, (await items.List(task.Id, default)).ItemsTotal);
    }

    [PlanningFact]
    public async Task HistoryIsPerUserAndRejectsUnknownKindsAndPages()
    {
        using var owner = new PlanningHarness(database.Source!);
        var task = await Make(owner);
        using var other = new PlanningHarness(database.Source!);
        Assert.Empty((await History(other).List("task", task.Id, 0, 20, default)).Versions);
        var nothing = await Assert.ThrowsAsync<ApiErrorException>(() =>
            History(other).Undo("task", task.Id, null, default)
        );
        Assert.Equal("nothing_to_undo", nothing.Message);
        await Assert.ThrowsAsync<ApiErrorException>(() => History(owner).List("note", null, 0, 20, default));
        await Assert.ThrowsAsync<ApiErrorException>(() => History(owner).List("task", null, 0, 101, default));
    }
}
