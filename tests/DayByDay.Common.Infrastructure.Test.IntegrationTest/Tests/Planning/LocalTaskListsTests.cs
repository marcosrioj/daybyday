using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

[Collection("planning")]
public sealed class LocalTaskListsTests(PlanningDatabase database)
{
    private static readonly DateOnly Day = new(2026, 12, 21);

    private static ITaskListService Lists(PlanningHarness h) => h.Get<ITaskListService>();

    private static async Task<string> Task(PlanningHarness h, string title, string list) =>
        await h.Tasks.Create(new(list, title, "", Day, false), CancellationToken.None);

    private static async Task<string[]> Titles(PlanningHarness h) =>
        (await h.Tasks.List(CancellationToken.None)).Lists.Select(list => list.Title).ToArray();

    [PlanningFact]
    public async Task ListsAreCreatedRenamedAndOrderedAfterTheOnesThatExist()
    {
        using var h = new PlanningHarness(database.Source!);
        await Task(h, "First", "@default");
        var work = await Lists(h).Create("  Work  ", CancellationToken.None);
        var home = await Lists(h).Create("Home", CancellationToken.None);

        Assert.Equal(["My Tasks", "Work", "Home"], await Titles(h));

        Assert.Equal(home, await Lists(h).Rename(home, "Home and garden", CancellationToken.None));
        Assert.Equal(["My Tasks", "Work", "Home and garden"], await Titles(h));
        // A task is found through its list.
        var task = await h.Tasks.Find(await Task(h, "Mow", work), CancellationToken.None);
        Assert.Equal(work, task.ListId);
        Assert.Contains("task_list_create", h.Log.Entries.Select(entry => entry.Action));
        Assert.Contains("task_list_rename", h.Log.Entries.Select(entry => entry.Action));
    }

    [PlanningFact]
    public async Task NamesAreCheckedTrimmedUniqueAndBounded()
    {
        using var h = new PlanningHarness(database.Source!);
        var work = await Lists(h).Create("Work", CancellationToken.None);
        foreach (var bad in new[] { "", "   ", new string('x', 201), "line\nbreak" })
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                Lists(h).Create(bad, CancellationToken.None)
            );
            Assert.Equal("invalid_task_list", error.Message);
        }
        var twin = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Lists(h).Create(" work ", CancellationToken.None)
        );
        Assert.Equal("invalid_task_list", twin.Message);
        // Renaming a list to its own name, even in another case, is allowed.
        await Lists(h).Rename(work, "WORK", CancellationToken.None);
        Assert.Equal(["WORK"], await Titles(h));
        var other = await Lists(h).Create("Home", CancellationToken.None);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            Lists(h).Rename(other, "work", CancellationToken.None)
        );
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Lists(h).Rename(Guid.NewGuid().ToString("D"), "Nowhere", CancellationToken.None)
        );
        Assert.Equal("task_missing", missing.Message);
    }

    [PlanningFact]
    public async Task ListsAreLimitedToOneHundred()
    {
        using var h = new PlanningHarness(database.Source!);
        string first = "";
        for (var index = 0; index < 100; index++)
        {
            var id = await Lists(h).Create("List " + index, CancellationToken.None);
            first = index == 0 ? id : first;
        }
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Lists(h).Create("One more", CancellationToken.None)
        );
        Assert.Equal("invalid_task_list", error.Message);
        Assert.True(await Lists(h).Delete(first, null, false, CancellationToken.None));
        await Lists(h).Create("One more", CancellationToken.None);
    }

    [PlanningFact]
    public async Task AnEmptyListIsDeletedAtOnceAndAFullOneNeedsADecision()
    {
        using var h = new PlanningHarness(database.Source!);
        var empty = await Lists(h).Create("Empty", CancellationToken.None);
        var full = await Lists(h).Create("Full", CancellationToken.None);
        await Task(h, "One", full);
        await Task(h, "Two", full);

        Assert.True(await Lists(h).Delete(empty, null, false, CancellationToken.None));
        Assert.Equal(["Full"], await Titles(h));

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Lists(h).Delete(full, null, false, CancellationToken.None)
        );
        Assert.Equal("task_list_not_empty", refused.Message);
        Assert.Equal(2, refused.Details!["taskCount"]);
        Assert.Equal(2, (await h.Tasks.List(CancellationToken.None)).Tasks.Length);

        var spare = await Lists(h).Create("Spare", CancellationToken.None);
        var both = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Lists(h).Delete(full, spare, true, CancellationToken.None)
        );
        Assert.Equal("invalid_task_list", both.Message);
        var self = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Lists(h).Delete(full, full, false, CancellationToken.None)
        );
        Assert.Equal("invalid_task_list", self.Message);
    }

    [PlanningFact]
    public async Task DeletingAListCanMoveItsTasksKeepingTheirOrderAndSubtasks()
    {
        using var h = new PlanningHarness(database.Source!);
        var from = await Lists(h).Create("From", CancellationToken.None);
        var to = await Lists(h).Create("To", CancellationToken.None);
        await Task(h, "Already there", to);
        var parent = await Task(h, "Parent", from);
        await Task(h, "Sibling", from);
        await h.Tasks.Create(new(from, "Child", "", Day, false, ParentId: parent), CancellationToken.None);

        Assert.True(await Lists(h).Delete(from, to, false, CancellationToken.None));

        var page = await h.Tasks.List(CancellationToken.None);
        Assert.Equal(["To"], page.Lists.Select(list => list.Title).ToArray());
        Assert.All(page.Tasks, task => Assert.Equal(to, task.ListId));
        Assert.Equal(
            ["Already there", "Parent", "Sibling", "Child"],
            page.Tasks.Select(task => task.Title).ToArray()
        );
        var child = page.Tasks.Single(task => task.Title == "Child");
        Assert.Equal(parent, child.ParentId);
        Assert.All(page.Tasks.Where(task => task.Title != "Already there"), task =>
            Assert.StartsWith("v2", task.Etag)
        );
    }

    [PlanningFact]
    public async Task DeletingAListCanDeleteItsTasksAndTheHistoryKeepsThem()
    {
        using var h = new PlanningHarness(database.Source!);
        var list = await Lists(h).Create("Temporary", CancellationToken.None);
        var keep = await Lists(h).Create("Keep", CancellationToken.None);
        var task = await h.Tasks.Find(await Task(h, "Doomed", list), CancellationToken.None);
        await Task(h, "Safe", keep);

        Assert.True(await Lists(h).Delete(list, null, true, CancellationToken.None));
        var page = await h.Tasks.List(CancellationToken.None);
        Assert.Equal(["Safe"], page.Tasks.Select(item => item.Title).ToArray());
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Tasks.Get(task.Id, task.ListId, CancellationToken.None)
        );
        Assert.Equal("task_missing", missing.Message);
        Assert.Contains("task_list_delete", h.Log.Entries.Select(entry => entry.Action));
        using var db = h.Db();
        Assert.Single(
            db.RecordVersions.Where(row => row.RecordId == Guid.Parse(task.Id) && row.Operation == "delete")
        );
    }

    [PlanningFact]
    public async Task ADeletedListFreesItsNameAndAFirstTaskStillCreatesMyTasks()
    {
        using var h = new PlanningHarness(database.Source!);
        var list = await Lists(h).Create("Reading", CancellationToken.None);
        await Lists(h).Delete(list, null, false, CancellationToken.None);
        await Lists(h).Create("Reading", CancellationToken.None);

        using var other = new PlanningHarness(database.Source!);
        var id = await Task(other, "First ever", "@default");
        var page = await other.Tasks.List(CancellationToken.None);
        Assert.Equal(["My Tasks"], page.Lists.Select(item => item.Title).ToArray());
        Assert.Equal(id, page.Tasks.Single().Id);
    }

    // A sync brings the first list of the provider to the position that the first list here already has. A request that is
    // sent again must reach the same list, or it makes a second task there.
    [PlanningFact]
    public async Task TheDefaultListStaysTheSameWhenAnotherOneTakesItsPosition()
    {
        using var h = new PlanningHarness(database.Source!);
        // The newer list has the lower ID, so the order cannot come from the IDs.
        foreach (var (title, id, days) in new[] { ("Here", "ff", 0), ("Brought", "00", 1) })
        {
            var created = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero).AddDays(days);
            await using var db = h.Db();
            db.TaskLists.Add(
                new TaskListEntry
                {
                    Id = Guid.Parse(id + Guid.NewGuid().ToString("N")[2..]),
                    UserId = h.User.UserId,
                    Title = title,
                    Position = 0,
                    Version = 1,
                    CreatedUtc = created,
                    UpdatedUtc = created,
                    SyncState = "local_only",
                }
            );
            await db.SaveChangesAsync();
        }

        Assert.Equal(["Here", "Brought"], await Titles(h));
        var task = await h.Tasks.Find(await Task(h, "Call the bank", "@default"), CancellationToken.None);
        Assert.Equal((await h.Tasks.List(CancellationToken.None)).Lists[0].Id, task.ListId);
    }

    [PlanningFact]
    public async Task OneUserNeverSeesOrChangesAnothersLists()
    {
        using var alice = new PlanningHarness(database.Source!);
        using var bob = new PlanningHarness(database.Source!);
        var list = await Lists(alice).Create("Alice only", CancellationToken.None);
        await Lists(bob).Create("Alice only", CancellationToken.None);

        Assert.Single((await bob.Tasks.List(CancellationToken.None)).Lists);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            Lists(bob).Rename(list, "Bob renamed it", CancellationToken.None)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            Lists(bob).Delete(list, null, false, CancellationToken.None)
        );
        Assert.Equal(
            "Alice only",
            Assert.Single((await alice.Tasks.List(CancellationToken.None)).Lists).Title
        );
    }
}
