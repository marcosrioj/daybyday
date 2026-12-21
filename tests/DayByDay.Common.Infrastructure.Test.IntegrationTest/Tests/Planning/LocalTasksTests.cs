using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Models.Planning.Dtos.Planner;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

[Collection("planning")]
public sealed class LocalTasksTests(PlanningDatabase database)
{
    private static readonly DateOnly Day = new(2026, 12, 21);

    private static GoogleTaskCreateRequestDto Draft(string title = "Pack a bag", DateOnly? due = null) =>
        new("@default", title, "Water bottle", due ?? Day, false);

    private static async Task<GoogleTaskDto> Make(
        PlanningHarness h,
        GoogleTaskCreateRequestDto? draft = null
    ) =>
        await h.Tasks.Find(
            await h.Tasks.Create(draft ?? Draft(), CancellationToken.None),
            CancellationToken.None
        );

    [PlanningFact]
    public async Task CreateReadsBackWithoutGoogleAndStartsLocalOnly()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);

        Assert.Equal("Pack a bag", task.Title);
        Assert.Equal("Water bottle", task.Description);
        Assert.Equal(Day, task.DueDate);
        Assert.False(task.Completed);
        Assert.Equal("v1", task.Etag);
        Assert.Equal("local_only", task.SyncState);
        var page = await h.Tasks.List(CancellationToken.None);
        Assert.True(page.Connected);
        Assert.Single(page.Lists);
        Assert.Equal(task.ListId, page.Lists[0].Id);
        Assert.Contains("task_create", h.Log.Entries.Select(entry => entry.Action));
        Assert.Equal(task.Id, (await h.Tasks.Get(task.Id, task.ListId, CancellationToken.None)).Id);
    }

    [PlanningFact]
    public async Task DescriptionsBeyondTheGoogleLimitAreAcceptedUpToTheLocalLimit()
    {
        using var h = new PlanningHarness(database.Source!);
        var long8k = new string('x', 8193);
        var task = await Make(h, Draft() with { Description = long8k });
        Assert.Equal(8193, task.Description.Length);

        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Tasks.Create(Draft() with { Description = new string('y', 200_001) }, CancellationToken.None)
        );
        Assert.Equal("description_too_long", error.Message);
    }

    [PlanningFact]
    public async Task UpdateRequiresTheLatestEtagAndBumpsIt()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var update = new GoogleTaskUpdateRequestDto(task.Etag, task.ListId, "Pack two bags", "", null, false);
        await h.Tasks.Update(task.Id, update, CancellationToken.None);

        var saved = await h.Tasks.Find(task.Id, CancellationToken.None);
        Assert.Equal("Pack two bags", saved.Title);
        Assert.Null(saved.DueDate);
        Assert.Equal("v2", saved.Etag);
        var stale = await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Tasks.Update(task.Id, update, CancellationToken.None)
        );
        Assert.Equal(409, stale.Status);
    }

    [PlanningFact]
    public async Task PatchLeavesAbsentFieldsAloneAndNullClearsAndAppendAddsText()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h, Draft() with { Deadline = Day.AddDays(3) });

        var patch = new TaskPatchDto
        {
            Etag = task.Etag,
            DescriptionAppend = "Chargers",
            Deadline = null,
            Priority = 3,
        };
        await h.Patches.Patch(task.Id, patch, CancellationToken.None);
        var saved = await h.Tasks.Find(task.Id, CancellationToken.None);

        Assert.Equal("Pack a bag", saved.Title);
        Assert.Equal(Day, saved.DueDate);
        Assert.Equal("Water bottle\nChargers", saved.Description);
        Assert.Null(saved.Deadline);
        Assert.Equal(3, saved.Priority);
    }

    [PlanningFact]
    public async Task PatchParsedFromJsonKnowsAbsentFromNull()
    {
        var patch = System.Text.Json.JsonSerializer.Deserialize<TaskPatchDto>(
            """{"etag":"v1","dueDate":null,"title":"Renamed"}""",
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
        )!;
        Assert.True(patch.Has(nameof(TaskPatchDto.DueDate)));
        Assert.True(patch.Has(nameof(TaskPatchDto.Title)));
        Assert.False(patch.Has(nameof(TaskPatchDto.Description)));
        await Task.CompletedTask;
    }

    [PlanningFact]
    public async Task SearchFiltersPagesAndCountsOnTheServer()
    {
        using var h = new PlanningHarness(database.Source!);
        for (var index = 0; index < 7; index++)
        {
            await Make(h, Draft($"Report {index}", Day.AddDays(index)));
        }
        await Make(h, Draft("Reunião de equipe", Day));

        var page = await h.Tasks.Search(
            new(DueFrom: Day, DueTo: Day.AddDays(2), Limit: 2),
            CancellationToken.None
        );
        Assert.Equal(2, page.Tasks.Length);
        Assert.True(page.HasMore);
        Assert.Equal(4, page.Total);

        var accents = await h.Tasks.Search(new(Search: "reuniao"), CancellationToken.None);
        Assert.Single(accents.Tasks);
        var summary = await h.Tasks.Search(new(Fields: "summary", Limit: 100), CancellationToken.None);
        Assert.All(summary.Tasks, item => Assert.IsType<GoogleTaskSummaryDto>(item));
        Assert.Equal(8, summary.Total);
    }

    [PlanningFact]
    public async Task CompletionNeedsTheDateAndSetsTheTime()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Tasks.SetCompletion(
                task.Id,
                new(task.Etag, task.ListId, Day.AddDays(1), true),
                CancellationToken.None
            )
        );
        await h.Tasks.SetCompletion(task.Id, new(task.Etag, task.ListId, Day, true), CancellationToken.None);
        var done = await h.Tasks.Find(task.Id, CancellationToken.None);
        Assert.True(done.Completed);
        Assert.Equal(h.Clock.Now, done.CompletedUtc);
        await h.Tasks.SetCompletion(task.Id, new(done.Etag, done.ListId, Day, false), CancellationToken.None);
        Assert.Null((await h.Tasks.Find(task.Id, CancellationToken.None)).CompletedUtc);
    }

    [PlanningFact]
    public async Task DeleteWritesATombstoneThatChangesReportsAndHidesTheTask()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        h.Clock.Advance(TimeSpan.FromMinutes(5));
        await h.Tasks.Delete(task.Id, task.ListId, task.Etag, CancellationToken.None);

        await Assert.ThrowsAsync<ApiErrorException>(() => h.Tasks.Find(task.Id, CancellationToken.None));
        Assert.Empty((await h.Tasks.List(CancellationToken.None)).Tasks);
        var changes = await h.Tasks.Changes(h.Clock.Now.AddMinutes(-1), CancellationToken.None);
        Assert.True(Assert.Single(changes.Changes).Deleted);
    }

    [PlanningFact]
    public async Task SubtasksFollowTheirParentAndAreDeletedWithIt()
    {
        using var h = new PlanningHarness(database.Source!);
        var parent = await Make(h);
        var childId = await h.Tasks.Create(
            Draft("Wrap gift") with
            {
                ParentId = parent.Id,
            },
            CancellationToken.None
        );
        var child = await h.Tasks.Find(childId, CancellationToken.None);
        Assert.Equal(parent.Id, child.ParentId);

        await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Tasks.Create(Draft("Too deep") with { ParentId = childId }, CancellationToken.None)
        );
        await h.Tasks.Delete(parent.Id, parent.ListId, parent.Etag, CancellationToken.None);
        Assert.Empty((await h.Tasks.List(CancellationToken.None)).Tasks);
    }

    [PlanningFact]
    public async Task CompletingARepeatingTaskOpensTheNextOneAndHonoursCount()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h, Draft("Water plants") with { Recurrence = "RRULE:FREQ=WEEKLY;COUNT=2" });
        await h.Tasks.CompleteDay(
            task.Id,
            new(task.Etag, task.ListId, Day, Day.AddDays(7)),
            CancellationToken.None
        );

        var open = await h.Tasks.Search(new(Status: "open"), CancellationToken.None);
        var next = Assert.IsType<GoogleTaskDto>(Assert.Single(open.Tasks));
        Assert.Equal(Day.AddDays(7), next.DueDate);
        Assert.Equal("RRULE:FREQ=WEEKLY;COUNT=1", next.Recurrence);
        await h.Tasks.SetCompletion(
            next.Id,
            new(next.Etag, next.ListId, next.DueDate, true),
            CancellationToken.None
        );
        Assert.Empty((await h.Tasks.Search(new(Status: "open"), CancellationToken.None)).Tasks);
    }

    [PlanningFact]
    public async Task AFullUpdateSetsKeepsAndStopsTheRepeatRuleAndTheReminders()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var remind = new DateTimeOffset(2026, 12, 21, 14, 30, 0, TimeSpan.Zero);
        GoogleTaskUpdateRequestDto Edit(GoogleTaskDto current, string? rule, TaskReminderDto[]? reminders) =>
            new(
                current.Etag,
                current.ListId,
                current.Title,
                current.Description,
                current.DueDate,
                current.Completed,
                Reminders: reminders,
                Recurrence: rule
            );

        await h.Tasks.Update(
            task.Id,
            Edit(task, "RRULE:FREQ=WEEKLY;BYDAY=MO,WE", [new(remind), new(remind)]),
            CancellationToken.None
        );
        var repeating = await h.Tasks.Find(task.Id, CancellationToken.None);
        Assert.Equal("RRULE:FREQ=WEEKLY;BYDAY=MO,WE", repeating.Recurrence);
        Assert.Equal([remind], repeating.Reminders!.Select(item => item.AtUtc).ToArray());

        // A request without the fields leaves both alone.
        await h.Tasks.Update(
            task.Id,
            Edit(repeating, null, null) with
            {
                Title = "Renamed",
            },
            CancellationToken.None
        );
        var kept = await h.Tasks.Find(task.Id, CancellationToken.None);
        Assert.Equal("Renamed", kept.Title);
        Assert.Equal("RRULE:FREQ=WEEKLY;BYDAY=MO,WE", kept.Recurrence);
        Assert.Single(kept.Reminders!);

        var bad = await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Tasks.Update(task.Id, Edit(kept, "RRULE:FREQ=HOURLY", null), CancellationToken.None)
        );
        Assert.Equal("invalid_google_task", bad.Message);

        // "none" stops the repeat and an empty list clears the reminders.
        await h.Tasks.Update(task.Id, Edit(kept, "none", []), CancellationToken.None);
        var stopped = await h.Tasks.Find(task.Id, CancellationToken.None);
        Assert.Null(stopped.Recurrence);
        Assert.Empty(stopped.Reminders ?? []);

        // A repeating task needs a scheduled date.
        var undated = await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Tasks.Update(
                task.Id,
                Edit(stopped, "RRULE:FREQ=DAILY", null) with
                {
                    DueDate = null,
                },
                CancellationToken.None
            )
        );
        Assert.Equal("invalid_google_task", undated.Message);
    }

    [PlanningFact]
    public async Task OccurrencesExpandTheRuleFromTheOpenTask()
    {
        using var h = new PlanningHarness(database.Source!);
        await Make(h, Draft("Stretch") with { Recurrence = "RRULE:FREQ=DAILY;INTERVAL=2" });
        var page = await h.Tasks.Occurrences(Day, Day.AddDays(7), CancellationToken.None);
        Assert.Equal(
            [Day, Day.AddDays(2), Day.AddDays(4), Day.AddDays(6)],
            page.Occurrences.Select(item => item.ScheduledDate).ToArray()
        );
    }

    [PlanningFact]
    public async Task OneUserNeverSeesOrChangesAnothersTasks()
    {
        using var alice = new PlanningHarness(database.Source!);
        using var bob = new PlanningHarness(database.Source!);
        var task = await Make(alice);

        Assert.Empty((await bob.Tasks.List(CancellationToken.None)).Tasks);
        await Assert.ThrowsAsync<ApiErrorException>(() => bob.Tasks.Find(task.Id, CancellationToken.None));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            bob.Tasks.Delete(task.Id, task.ListId, task.Etag, CancellationToken.None)
        );
        Assert.Empty(
            (await bob.Tasks.Changes(DateTimeOffset.MinValue.AddYears(1), CancellationToken.None)).Changes
        );
        Assert.Single((await alice.Tasks.List(CancellationToken.None)).Tasks);
    }
}
