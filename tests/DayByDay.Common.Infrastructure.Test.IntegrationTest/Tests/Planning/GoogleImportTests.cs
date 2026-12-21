using System.Text.Json;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Business.TaskItem.Persistence;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

[Collection("planning")]
public sealed class GoogleImportTests(PlanningDatabase database)
{
    private static readonly DateOnly Monday = new(2026, 12, 21);

    private static GoogleTaskDto Task(
        string id,
        string list,
        string title,
        string? parent = null,
        bool done = false,
        DateOnly? due = null,
        string etag = "e1"
    ) =>
        new(
            id,
            etag,
            list,
            title,
            "Notes for " + title,
            due,
            done,
            false,
            parent,
            null,
            null,
            new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
            done ? new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero) : null,
            []
        );

    private static GoogleEvent Event(
        string id,
        string title,
        GoogleEvent.When start,
        GoogleEvent.When end,
        string? recurring = null,
        GoogleEvent.When? original = null,
        string[]? rule = null,
        string status = "confirmed",
        string etag = "g1",
        JsonElement[]? attendees = null
    ) =>
        new(
            id,
            etag,
            status,
            title,
            "",
            start,
            end,
            recurring,
            original,
            rule,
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
            attendees,
            null
        );

    private static GoogleEvent.When At(int day, int hour, string? zone = "America/Toronto") =>
        new(null, new DateTimeOffset(2026, 12, day, hour + 5, 0, 0, TimeSpan.Zero), zone);

    private static GoogleTaskOccurrences.ScheduledTask Repeating(
        string id,
        string title,
        DateOnly day,
        GoogleTaskRecurrence rule
    ) =>
        new(
            new("mcp/" + id, title, day, false, "Every week", null, null, true, null, false),
            rule,
            "list-a",
            "",
            "",
            ""
        );

    private static ImportData Data(string taskEtag = "e1", string eventEtag = "g1") =>
        new(
            [new("list-a", "Personal"), new("list-b", "Work")],
            [
                Task("t1", "list-a", "Parent", due: Monday, etag: taskEtag),
                Task("t2", "list-a", "Child", parent: "t1"),
                Task("t3", "list-a", "Water the plants", due: Monday.AddDays(1)),
                Task("t4", "list-b", "Done already", done: true),
            ],
            [
                Repeating(
                    "r1",
                    "Water the plants",
                    Monday.AddDays(1),
                    new(null, new(["TUESDAY", "FRIDAY"]), null, null, 2, null, null)
                ),
            ],
            [
                Event(
                    "e1",
                    "Dentist",
                    At(22, 10),
                    At(22, 11),
                    etag: eventEtag,
                    attendees:
                    [
                        JsonSerializer.SerializeToElement(
                            new
                            {
                                email = "Ana@Example.test",
                                displayName = "Ana",
                                responseStatus = "accepted",
                            }
                        ),
                    ]
                ),
                Event("s1", "Stand-up", At(21, 9), At(21, 10), rule: ["RRULE:FREQ=WEEKLY;BYDAY=MO"]),
                Event(
                    "s1_20261228T140000Z",
                    "Stand-up (moved)",
                    At(28, 11),
                    At(28, 12),
                    recurring: "s1",
                    original: new(
                        null,
                        new DateTimeOffset(2026, 12, 28, 14, 0, 0, TimeSpan.Zero),
                        "America/Toronto"
                    )
                ),
                Event(
                    "s1_20270104T140000Z",
                    "",
                    new(null, null, null),
                    new(null, null, null),
                    recurring: "s1",
                    original: new(
                        null,
                        new DateTimeOffset(2027, 1, 4, 14, 0, 0, TimeSpan.Zero),
                        "America/Toronto"
                    ),
                    status: "cancelled"
                ),
            ]
        );

    private static ImportStore Store(PlanningHarness h) => h.Get<ImportStore>();

    [PlanningFact]
    public async Task ImportCopiesListsTasksSubtasksRecurrencesAndEventsAndReportsTheCounts()
    {
        using var h = new PlanningHarness(database.Source!);
        var report = await Store(h).Apply(Data(), false, default);

        Assert.True(report.Connected);
        Assert.Equal(new ImportCountsDto(0, 0, 0, 0, 0, 0, 0), report.Before);
        Assert.Equal(new ImportCountsDto(2, 4, 1, 3, 2, 1, 2), report.Google);
        Assert.Equal(report.Google, report.After);
        Assert.Equal(2 + 4 + 4, report.Created);

        var page = await h.Tasks.List(default);
        Assert.Equal(["Personal", "Work"], page.Lists.Select(list => list.Title));
        var parent = page.Tasks.Single(task => task.Title == "Parent");
        var child = page.Tasks.Single(task => task.Title == "Child");
        Assert.Equal(parent.Id, child.ParentId);
        var found = await h.Tasks.Find(parent.Id, default);
        Assert.Equal("synced", found.SyncState);
        Assert.NotNull(found.LastSyncedUtc);
        Assert.Equal("Notes for Parent", found.Description);
        var repeating = await h.Tasks.Find(
            page.Tasks.Single(task => task.Title == "Water the plants").Id,
            default
        );
        Assert.Equal("RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=TU,FR", repeating.Recurrence);

        var db = h.Db();
        var google = db.Tasks.Where(row => row.UserId == h.User.UserId).Select(row => row.GoogleId).ToArray();
        Assert.Contains("t1", google);
        Assert.Contains("t3", google);
        var events = db.Events.Where(row => row.UserId == h.User.UserId).ToArray();
        var series = events.Single(row => row.RecurrenceRule != null);
        Assert.Equal("s1", series.GoogleId);
        Assert.Equal("America/Toronto", series.Zone);
        var moved = events.Single(row => row.GoogleId == "s1_20261228T140000Z");
        Assert.Equal(series.Id, moved.SeriesId);
        Assert.False(moved.Cancelled);
        var cancelled = events.Single(row => row.GoogleId == "s1_20270104T140000Z");
        Assert.True(cancelled.Cancelled);
        Assert.Equal(new DateTimeOffset(2027, 1, 4, 14, 0, 0, TimeSpan.Zero), cancelled.StartUtc);
        Assert.Equal(series.EndUtc - series.StartUtc, cancelled.EndUtc - cancelled.StartUtc);
        var dentist = events.Single(row => row.GoogleId == "e1");
        Assert.Contains("ana@example.test", dentist.AttendeesJson);
        Assert.Equal("synced", dentist.SyncState);
    }

    [PlanningFact]
    public async Task RunningTheImportAgainChangesNothingUntilGoogleChanges()
    {
        using var h = new PlanningHarness(database.Source!);
        await Store(h).Apply(Data(), false, default);
        var again = await Store(h).Apply(Data(), false, default);
        Assert.Equal((0, 0, 0), (again.Created, again.Updated, again.Skipped));
        Assert.Equal(10, again.Unchanged);
        Assert.Equal(again.Before, again.After);

        var changed = await Store(h).Apply(Data("e2", "g2"), false, default);
        Assert.Equal((0, 2, 8), (changed.Created, changed.Updated, changed.Unchanged));
    }

    [PlanningFact]
    public async Task LocalEditsWaitingToBePushedAreNeverOverwritten()
    {
        using var h = new PlanningHarness(database.Source!);
        await Store(h).Apply(Data(), false, default);
        var parent = (await h.Tasks.List(default)).Tasks.Single(task => task.Title == "Parent");
        await h.Patches.Patch(
            parent.Id,
            new() { Etag = (await h.Tasks.Find(parent.Id, default)).Etag, Title = "Edited here" },
            default
        );

        // Google holds the same version, so the edit keeps waiting to be pushed.
        var same = await Store(h).Apply(Data(), false, default);
        Assert.Equal(1, same.Skipped);
        Assert.Equal("pending_push", (await h.Tasks.Find(parent.Id, default)).SyncState);

        // Google changed it too: both versions survive, and the record becomes a conflict.
        var report = await Store(h).Apply(Data("e9"), false, default);
        Assert.Equal(1, report.Skipped);
        Assert.Contains(report.Notes, note => note.Contains("Nothing was overwritten"));
        var task = await h.Tasks.Find(parent.Id, default);
        Assert.Equal("Edited here", task.Title);
        Assert.Equal("conflict", task.SyncState);
    }

    [PlanningFact]
    public async Task ADryRunReportsTheChangesAndSavesNothing()
    {
        using var h = new PlanningHarness(database.Source!);
        var report = await Store(h).Apply(Data(), true, default);
        Assert.Equal(10, report.Created);
        Assert.Contains("Dry run: nothing was saved.", report.Notes);
        Assert.Equal(
            new ImportCountsDto(0, 0, 0, 0, 0, 0, 0),
            (await Store(h).Apply(Data(), true, default)).Before
        );
        Assert.Empty((await h.Tasks.List(default)).Lists);
    }

    [PlanningFact]
    public async Task ARepeatingTaskWithNoMatchBecomesItsOwnLocalTask()
    {
        using var h = new PlanningHarness(database.Source!);
        var data = Data() with
        {
            Recurring =
            [
                Repeating(
                    "r2",
                    "Monthly report",
                    Monday.AddDays(9),
                    new(null, null, new(15, null), null, null, null, null)
                ),
            ],
        };
        await Store(h).Apply(data, false, default);
        var task = (await h.Tasks.List(default)).Tasks.Single(item => item.Title == "Monthly report");
        var found = await h.Tasks.Find(task.Id, default);
        Assert.Equal("RRULE:FREQ=MONTHLY;BYMONTHDAY=15", found.Recurrence);
        Assert.Equal(Monday.AddDays(9), found.DueDate);
        Assert.Equal(0, (await Store(h).Apply(data, false, default)).Created);
    }

    [PlanningFact]
    public async Task WithoutAConnectionNothingIsReadAndTheLocalDataStaysAsItIs()
    {
        using var h = new PlanningHarness(database.Source!);
        await h.Tasks.Create(new("@default", "Mine", "", null, false), default);
        var report = await Store(h).Apply(null, false, default);
        Assert.False(report.Connected);
        Assert.Equal(1, report.After.Tasks);
        var status = await Store(h).Status(false, default);
        Assert.Equal(1, status.LocalOnly);
        Assert.False(status.GoogleConnected);
    }
}
