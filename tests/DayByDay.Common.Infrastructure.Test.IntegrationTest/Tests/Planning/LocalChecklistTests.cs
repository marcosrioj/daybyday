using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

[Collection("planning")]
public sealed class LocalChecklistTests(PlanningDatabase database)
{
    private static async Task<TaskDto> Make(PlanningHarness h) =>
        await h.Tasks.Find(
            await h.Tasks.Create(new("@default", "Plan the trip", "", null, false), CancellationToken.None),
            CancellationToken.None
        );

    private static ITaskChecklistService Items(PlanningHarness h) => h.Get<ITaskChecklistService>();

    [PlanningFact]
    public async Task ItemsAreCreatedUpdatedReorderedAndDeleted()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var items = Items(h);

        var first = await items.Add(task.Id, null, new("Book the hotel"), default);
        var second = await items.Add(task.Id, null, new("Pack the bag", "pack"), default);
        var list = await items.List(task.Id, default);
        Assert.Equal(2, list.ItemsTotal);
        Assert.Equal(0, list.ItemsChecked);
        Assert.Equal(["Book the hotel", "Pack the bag"], list.Items.Select(item => item.Text));
        Assert.Equal("pack", list.Items[1].Key);

        Assert.True(await items.Update(task.Id, first, new(Checked: true), default));
        Assert.True(
            await items.Update(task.Id, second, new(Text: "Pack the small bag", Position: 0), default)
        );
        list = await items.List(task.Id, default);
        Assert.Equal(1, list.ItemsChecked);
        Assert.Equal(["Pack the small bag", "Book the hotel"], list.Items.Select(item => item.Text));
        Assert.NotNull(list.Items[1].CheckedUtc);

        var summary = await h.Tasks.Find(task.Id, default);
        Assert.Equal((2, 1), (summary.ItemsTotal, summary.ItemsChecked));

        Assert.True(await items.Delete(task.Id, first, default));
        Assert.Equal(1, (await items.List(task.Id, default)).ItemsTotal);
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() =>
            items.Delete(task.Id, first, default)
        );
        Assert.Equal("checklist_item_missing", missing.Message);
    }

    [PlanningFact]
    public async Task BatchUpsertUsesTheNaturalKeyAndNeverOverwritesChecked()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var items = Items(h);

        var created = await items.Upsert(
            task.Id,
            null,
            [new("passport", "Check the passport"), new("tickets", "Print the tickets", true)],
            default
        );
        Assert.Equal(["created", "created"], created.Results.Select(result => result.Outcome));
        Assert.True(created.Results[1].Item.Checked);
        Assert.Equal(
            (2, 0, 0, 2, 1),
            (created.Created, created.Updated, created.Unchanged, created.ItemsTotal, created.ItemsChecked)
        );

        // The user ticks one item and unticks the other, then the agent syncs the same list again.
        var list = await items.List(task.Id, default);
        await items.Update(task.Id, list.Items[0].Id, new(Checked: true), default);
        await items.Update(task.Id, list.Items[1].Id, new(Checked: false), default);

        var again = await items.Upsert(
            task.Id,
            null,
            [
                new("passport", "Check the passport and visa", false),
                new("tickets", "Print the tickets", true),
                new("water", "Water"),
            ],
            default
        );
        Assert.Equal(["updated", "unchanged", "created"], again.Results.Select(result => result.Outcome));
        list = await items.List(task.Id, default);
        Assert.Equal(3, list.ItemsTotal);
        Assert.True(list.Items.Single(item => item.Key == "passport").Checked);
        Assert.False(list.Items.Single(item => item.Key == "tickets").Checked);
        Assert.Equal("Check the passport and visa", list.Items.Single(item => item.Key == "passport").Text);

        var repeat = await items.Upsert(task.Id, null, [new("water", "Water")], default);
        Assert.Equal("unchanged", Assert.Single(repeat.Results).Outcome);
        Assert.Equal(3, (await items.List(task.Id, default)).ItemsTotal);
    }

    [PlanningFact]
    public async Task ChecklistWritesCheckTheEtagAndRejectEmptyOrDuplicateInput()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var items = Items(h);

        await items.Add(task.Id, task.Etag, new("One"), default);
        await Assert.ThrowsAsync<ApiErrorException>(() => items.Add(task.Id, task.Etag, new("Two"), default));
        await Assert.ThrowsAsync<ApiErrorException>(() => items.Add(task.Id, null, new("  "), default));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            items.Upsert(task.Id, null, [new("a", "A"), new("a", "Again")], default)
        );
    }

    [PlanningFact]
    public async Task ItemsAreHiddenFromOtherUsers()
    {
        using var owner = new PlanningHarness(database.Source!);
        var task = await Make(owner);
        await Items(owner).Add(task.Id, null, new("Private"), default);

        using var other = new PlanningHarness(database.Source!);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => Items(other).List(task.Id, default));
        Assert.Equal(404, error.Status);
    }

    [PlanningFact]
    public async Task ChecklistChangesAreRecordedAndRemainVisibleInChanges()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        h.Clock.Advance(TimeSpan.FromMinutes(5));
        var since = h.Clock.Now;
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await Items(h).Upsert(task.Id, null, [new("a", "A")], default);
        var changes = await h.Tasks.Changes(since, default);
        Assert.Contains(changes.Changes, change => change.Id == task.Id);
        Assert.Contains("task_items_update", h.Log.Entries.Select(entry => entry.Action));
    }
}
