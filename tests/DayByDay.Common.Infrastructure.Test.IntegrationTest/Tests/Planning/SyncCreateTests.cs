using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// What the sync engine sends to Google that it did not send before: records created here, task lists deleted here and
// the repeat rule of a series. Every test runs the real engine and the real database against an in-memory Google.
[Collection("planning")]
public sealed class SyncCreateTests(PlanningDatabase database)
{
    private sealed class Credentials : IGoogleCalendarCredentials
    {
        public ValueTask<string?> GetAccessToken(CancellationToken ct) =>
            ValueTask.FromResult<string?>("fixture");
    }

    private const string Zone = "America/Toronto";

    private static PlanningHarness Start(PlanningDatabase database, FakeGoogle google) =>
        new(database.Source!, configure: services =>
        {
            services.AddSingleton<IGoogleSync>(google);
            services.AddSingleton<IGoogleCalendarCredentials>(new Credentials());
        });

    private static SyncEngine Engine(PlanningHarness h) => h.Get<SyncEngine>();

    private static string NewId() => Guid.NewGuid().ToString("N");

    private static async Task<TaskEntry> TaskRow(PlanningHarness h, string title)
    {
        await using var db = h.Db();
        return await db
            .Tasks.AsNoTracking()
            .FirstAsync(row => row.UserId == h.User.UserId && row.Title == title);
    }

    private static async Task<TaskListEntry> ListRow(PlanningHarness h, string title)
    {
        await using var db = h.Db();
        return await db
            .TaskLists.AsNoTracking()
            .FirstAsync(row => row.UserId == h.User.UserId && row.Title == title);
    }

    private static async Task<EventEntry> EventRow(PlanningHarness h, string title)
    {
        await using var db = h.Db();
        return await db
            .Events.AsNoTracking()
            .FirstAsync(row => row.UserId == h.User.UserId && row.Title == title && row.SeriesId == null);
    }

    private static async Task<SyncQueueEntry?> Queue(PlanningHarness h, Guid id)
    {
        await using var db = h.Db();
        return await db.SyncQueue.AsNoTracking().FirstOrDefaultAsync(row => row.RecordId == id);
    }

    private static DateTimeOffset Nine(DateOnly day) =>
        new DateTimeOffset(
            day.ToDateTime(new TimeOnly(9, 0)),
            TimeZoneInfo.FindSystemTimeZoneById(Zone).GetUtcOffset(day.ToDateTime(new TimeOnly(9, 0)))
        ).ToUniversalTime();

    private static readonly DateOnly Monday = new(2027, 3, 8);

    private static CalendarCreateRequestDto Weekly(string id, string title = "Standup", int? count = 4) =>
        new(
            id,
            title,
            "",
            Zone,
            StartUtc: Nine(Monday),
            EndUtc: Nine(Monday).AddHours(1),
            Recurrence: "weekly",
            RecurrenceCount: count
        );

    // ---- new records ----

    [PlanningFact]
    public async Task ANewLocalTaskItsSubtaskAndItsListAreCreatedInGoogleOnce()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        var parent = await h.Tasks.Create(
            new("@default", "Plan the trip", "Notes", new DateOnly(2026, 12, 24), false),
            default
        );
        await h.Tasks.Create(new("@default", "Book the flight", "", null, false, ParentId: parent), default);

        var run = await Engine(h).Run(default);
        // The list first, then a task before its subtask.
        Assert.Equal(["list:My Tasks", "task:Plan the trip", "task:Book the flight"], google.Created);
        Assert.Equal(3, run.Pushed);
        var task = await TaskRow(h, "Plan the trip");
        var sub = await TaskRow(h, "Book the flight");
        Assert.Equal(
            (SyncStates.Synced, google.Tasks[task.GoogleId!].Etag),
            (task.SyncState, task.GoogleEtag)
        );
        Assert.Equal(task.GoogleId, google.Tasks[sub.GoogleId!].ParentId);
        Assert.Equal("Notes", google.Tasks[task.GoogleId!].Description);
        Assert.Equal(new DateOnly(2026, 12, 24), google.Tasks[task.GoogleId!].DueDate);
        var list = await ListRow(h, "My Tasks");
        Assert.Equal(list.GoogleId, google.Tasks[task.GoogleId!].ListId);
        Assert.Equal(SyncStates.Synced, list.SyncState);

        // Later runs read Google, find every record linked, and create nothing.
        google.Calls.Clear();
        Assert.Equal(0, (await Engine(h).Run(default)).Pushed);
        Assert.Equal(0, (await Engine(h).Run(default)).Pushed);
        Assert.Equal(3, google.Created.Count);
        Assert.DoesNotContain(google.Calls, call => call.StartsWith("create"));
        Assert.Equal(2, google.Tasks.Count);
        Assert.Single(google.Lists.Values, title => title == "My Tasks");
        await using var db = h.Db();
        Assert.Equal(2, await db.Tasks.CountAsync(row => row.UserId == h.User.UserId));
        Assert.Equal(
            1,
            await db.TaskLists.CountAsync(row => row.UserId == h.User.UserId && row.Title == "My Tasks")
        );
    }

    [PlanningFact]
    public async Task ATaskAddedToAListGoogleAlreadyHoldsIsCreatedToo()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Existing", "list-b");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        var work = await ListRow(h, "Work");
        await h.Tasks.Create(new(work.Id.ToString("D"), "Added here", "", null, false), default);
        // A task added to a linked list used to wait as pending_push with no Google ID and never left.
        Assert.Equal(SyncStates.PendingPush, (await TaskRow(h, "Added here")).SyncState);

        Assert.Equal(1, (await Engine(h).Run(default)).Pushed);
        var row = await TaskRow(h, "Added here");
        Assert.Equal(SyncStates.Synced, row.SyncState);
        Assert.Equal("list-b", google.Tasks[row.GoogleId!].ListId);
        Assert.Equal(["task:Added here"], google.Created);
    }

    [PlanningFact]
    public async Task RecordsMadeBeforeGoogleWasConnectedAreCreatedOnTheFirstConnectedRunAndNeverTwice()
    {
        var google = new FakeGoogle { Connected = false };
        using var h = Start(database, google);
        await h.Tasks.Create(new("@default", "Old task", "", null, false), default);
        await h.Calendar.Create(
            new(NewId(), "Old event", "", Zone, StartUtc: Nine(Monday), EndUtc: Nine(Monday).AddHours(1)),
            default
        );
        Assert.False((await Engine(h).Run(default)).Connected);
        Assert.Empty(google.Created);
        Assert.Equal(SyncStates.LocalOnly, (await TaskRow(h, "Old task")).SyncState);

        google.Connected = true;
        await Engine(h).Run(default);
        Assert.Equal(["list:My Tasks", "task:Old task", "event:Old event"], google.Created);
        await Engine(h).Run(default);
        await Engine(h).Run(default);
        Assert.Equal(3, google.Created.Count);
        var local = await EventRow(h, "Old event");
        Assert.Equal((SyncStates.Synced, local.Id.ToString("N")), (local.SyncState, local.GoogleId));
        Assert.Equal(google.Events[local.GoogleId!].Etag, local.GoogleEtag);
    }

    [PlanningFact]
    public async Task ATaskWaitsForItsListAndIsCreatedOnceTheListExists()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        await h.Tasks.Create(new("@default", "Wait here", "", null, false), default);
        google.Failures.Enqueue(new ApiErrorException("google_tasks_busy", 503));

        var run = await Engine(h).Run(default);
        Assert.Equal((0, 1), (run.Pushed, run.Retrying));
        Assert.Empty(google.Created);
        Assert.DoesNotContain(google.Calls, call => call.StartsWith("create-task"));
        var queued = await Queue(h, (await ListRow(h, "My Tasks")).Id);
        Assert.Equal((SyncQueueEntry.Queued, 1), (queued!.State, queued.Attempts));
        Assert.Equal(SyncStates.LocalOnly, (await TaskRow(h, "Wait here")).SyncState);

        // Nothing is tried before the backoff ends.
        google.Calls.Clear();
        await Engine(h).Run(default);
        Assert.DoesNotContain(google.Calls, call => call.StartsWith("create"));

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(2, (await Engine(h).Run(default)).Pushed);
        Assert.Equal(["list:My Tasks", "task:Wait here"], google.Created);
        Assert.Null(await Queue(h, (await ListRow(h, "My Tasks")).Id));
    }

    [PlanningFact]
    public async Task AnInvalidNewTaskBecomesAConflictAndEitherChoiceIsSafe()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        await h.Tasks.Create(new("@default", "Seed", "", null, false), default);
        await Engine(h).Run(default);
        await h.Tasks.Create(new("@default", "Refused", "", null, false), default);
        await h.Tasks.Create(new("@default", "Discard", "", null, false), default);
        google.Failures.Enqueue(new ApiErrorException("invalid_google_task"));
        google.Failures.Enqueue(new ApiErrorException("invalid_google_task"));

        var run = await Engine(h).Run(default);
        Assert.Equal((0, 2, 0), (run.Pushed, run.Conflicts, run.Retrying));
        var refused = await TaskRow(h, "Refused");
        Assert.Equal(SyncStates.Conflict, refused.SyncState);
        var conflicts = await Engine(h).Conflicts(default);
        Assert.All(conflicts, item => Assert.Equal("invalid_google_task", item.Reason));
        Assert.All(conflicts, item => Assert.Null(item.Google));

        // A conflict is not tried again, and an edit does not hide it.
        google.Calls.Clear();
        await Engine(h).Run(default);
        Assert.DoesNotContain(google.Calls, call => call.StartsWith("create"));
        await h.Patches.Patch(
            refused.Id.ToString("D"),
            new TaskPatchDto { Etag = "v" + refused.Version, Title = "Refused, edited" },
            default
        );
        Assert.Equal(SyncStates.Conflict, (await TaskRow(h, "Refused, edited")).SyncState);

        var discard = await TaskRow(h, "Discard");
        await Engine(h).Resolve("task", refused.Id.ToString("D"), "mine", default);
        await Engine(h).Resolve("task", discard.Id.ToString("D"), "google", default);
        Assert.Equal(SyncStates.LocalOnly, (await TaskRow(h, "Refused, edited")).SyncState);
        Assert.NotNull((await TaskRow(h, "Discard")).DeletedUtc);

        // Mine is tried again once. The discarded record is never created.
        Assert.Equal(1, (await Engine(h).Run(default)).Pushed);
        Assert.Equal(["list:My Tasks", "task:Seed", "task:Refused, edited"], google.Created);
        Assert.Equal(SyncStates.Synced, (await TaskRow(h, "Refused, edited")).SyncState);
        Assert.Empty(await Engine(h).Conflicts(default));
    }

    [PlanningFact]
    public async Task AGoogleRecordThatMatchesIsLinkedInsteadOfCreatedAgain()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Buy milk", "list-a");
        var lonely = NewId();
        var kept = google.AddEvent("e1", "Haircut");
        using var h = Start(database, google);
        // A local list, task and events with no Google link, as after a restore of an older backup.
        var list = await h.Get<ITaskListService>().Create("Personal", default);
        await h.Tasks.Create(new(list, "Buy milk", "", new DateOnly(2026, 12, 22), false), default);
        await h.Calendar.Create(
            new(NewId(), "Haircut", "", "UTC", StartUtc: kept.Start!.DateTime, EndUtc: kept.End!.DateTime),
            default
        );
        google.AddEvent(lonely, "Dentist");
        await h.Calendar.Create(
            new(lonely, "Dentist", "", "UTC", StartUtc: Nine(Monday), EndUtc: Nine(Monday).AddHours(1)),
            default
        );

        var run = await Engine(h).Run(default);
        Assert.Empty(google.Created);
        Assert.Equal(0, run.Pushed);
        await using var db = h.Db();
        var rows = await db.Tasks.Where(row => row.UserId == h.User.UserId).ToArrayAsync();
        Assert.Equal(("t1", SyncStates.Synced), (Assert.Single(rows).GoogleId, rows[0].SyncState));
        var lists = await db
            .TaskLists.Where(row => row.UserId == h.User.UserId && row.Title == "Personal")
            .ToArrayAsync();
        Assert.Equal("list-a", Assert.Single(lists).GoogleId);
        var events = await db.Events.Where(row => row.UserId == h.User.UserId).ToArrayAsync();
        Assert.Equal(new[] { "e1", lonely }.Order(), events.Select(row => row.GoogleId!).Order());
    }

    [PlanningFact]
    public async Task ALostAnswerOnAnEventCreateIsFoundByItsIdInsteadOfCreatingASecondEvent()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        var id = NewId();
        await h.Calendar.Create(
            new(id, "Lost answer", "", Zone, StartUtc: Nine(Monday), EndUtc: Nine(Monday).AddHours(1)),
            default
        );
        // The first create reached Google, but its answer never came back.
        google.OnCreate = key => google.AddEvent(key, "Lost answer");

        var run = await Engine(h).Run(default);
        Assert.Equal(1, run.Pushed);
        Assert.Equal(0, run.Conflicts);
        var row = await EventRow(h, "Lost answer");
        Assert.Equal(
            (id, SyncStates.Synced, google.Events[id].Etag),
            (row.GoogleId, row.SyncState, row.GoogleEtag)
        );
        Assert.Single(google.Events);
        Assert.Empty(google.Created);
    }

    [PlanningFact]
    public async Task ARecordDeletedBeforeGoogleEverSawItIsNeverCreated()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        await h.Tasks.Create(new("@default", "Kept", "", null, false), default);
        await h.Tasks.Create(new("@default", "Dropped", "", null, false), default);
        var dropped = await TaskRow(h, "Dropped");
        await h.Tasks.Delete(dropped.Id.ToString("D"), "", "v" + dropped.Version, default);
        var gone = await h.Get<ITaskListService>().Create("Never sent", default);
        await h.Get<ITaskListService>().Delete(gone, null, false, default);

        await Engine(h).Run(default);
        Assert.Equal(["list:My Tasks", "task:Kept"], google.Created);
        Assert.DoesNotContain("Never sent", google.Lists.Values);
        Assert.Null((await TaskRow(h, "Dropped")).GoogleId);
    }

    [PlanningFact]
    public async Task ADescriptionLongerThanGoogleKeepsIsCreatedShortenedAndFlagged()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        var text = new string('x', 9000);
        await h.Tasks.Create(new("@default", "Long notes", text, null, false), default);
        await h.Calendar.Create(
            new(NewId(), "Long event", text, Zone, StartUtc: Nine(Monday), EndUtc: Nine(Monday).AddHours(1)),
            default
        );

        var run = await Engine(h).Run(default);
        Assert.Equal(2, run.Truncated);
        var task = await TaskRow(h, "Long notes");
        Assert.Equal(8192, google.Tasks[task.GoogleId!].Description.Length);
        Assert.Equal((9000, true), (task.Description.Length, task.PushTruncated));
        var local = await EventRow(h, "Long event");
        Assert.Equal(8192, google.Events[local.GoogleId!].Description!.Length);
        Assert.True(local.PushTruncated);
        // A later pull never replaces the full text with the short copy.
        google.Edit(task.GoogleId!, "Long notes");
        await Engine(h).Run(default);
        Assert.Equal(9000, (await TaskRow(h, "Long notes")).Description.Length);
    }

    [PlanningFact]
    public async Task ASignInThatExpiresWhileCreatingLeavesEverythingWaiting()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        await h.Tasks.Create(new("@default", "First", "", null, false), default);
        google.Failures.Enqueue(new ApiErrorException("google_reconnect", 503));

        var run = await Engine(h).Run(default);
        Assert.Contains(run.Notes, note => note.Contains("sign in again"));
        Assert.Empty(google.Created);
        Assert.Null(await Queue(h, (await ListRow(h, "My Tasks")).Id));
        Assert.Equal(2, (await Engine(h).Run(default)).Pushed);
    }

    [PlanningFact]
    public async Task ARunIsDueWhileANewRecordWaitsAndNotAfterItWasCreated()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        await h.Tasks.Create(new("@default", "One", "", null, false), default);
        await Engine(h).Run(default);
        Assert.False(await Engine(h).Due(default));

        await h.Tasks.Create(new("@default", "Two", "", null, false), default);
        Assert.True(await Engine(h).Due(default));
        await Engine(h).Run(default);
        Assert.False(await Engine(h).Due(default));

        // A record that Google refused is a conflict, and a conflict never keeps the worker busy.
        await h.Tasks.Create(new("@default", "Three", "", null, false), default);
        google.Failures.Enqueue(new ApiErrorException("invalid_google_task"));
        await Engine(h).Run(default);
        Assert.False(await Engine(h).Due(default));
    }

    [PlanningFact]
    public async Task ATaskNeverCarriesARepeatRuleToGoogleAndKeepsItLocallyAfterAPull()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        await h.Tasks.Create(
            new(
                "@default",
                "Water plants",
                "",
                new DateOnly(2026, 12, 22),
                false,
                Recurrence: "RRULE:FREQ=DAILY"
            ),
            default
        );
        await Engine(h).Run(default);
        var row = await TaskRow(h, "Water plants");
        Assert.Equal("RRULE:FREQ=DAILY", row.RecurrenceRule);
        Assert.Equal("Water plants", google.Tasks[row.GoogleId!].Title);

        // Google changes the task. The pull takes the new title and keeps the repeat rule that only exists here.
        google.Edit(row.GoogleId!, "Water the plants");
        await Engine(h).Run(default);
        var pulled = await TaskRow(h, "Water the plants");
        Assert.Equal("RRULE:FREQ=DAILY", pulled.RecurrenceRule);
        Assert.Equal(SyncStates.Synced, pulled.SyncState);
    }

    // ---- series ----

    [PlanningFact]
    public async Task ANewSeriesIsCreatedWithItsRepeatRuleAndEditingTheRuleIsPushedOnce()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        var id = await h.Calendar.Create(Weekly(NewId(), count: 4), default);

        await Engine(h).Run(default);
        Assert.Equal(["RRULE:FREQ=WEEKLY;COUNT=4"], google.Events[id].Recurrence!);
        var master = await EventRow(h, "Standup");
        Assert.Equal(SyncStates.Synced, master.SyncState);

        await h.Get<IEventPatchService>()
            .Patch(
                id,
                new EventPatchDto
                {
                    Etag = (await h.Calendar.Get(id, default)).Etag,
                    Scope = "series",
                    Recurrence = "daily",
                    RecurrenceCount = 3,
                },
                default
            );
        var run = await Engine(h).Run(default);
        Assert.Equal(1, run.Pushed);
        Assert.Equal(["RRULE:FREQ=DAILY;COUNT=3"], google.Events[id].Recurrence!);
        var etag = google.Events[id].Etag;

        // Nothing changed since, so nothing is written, and a rule that stays the same is left alone.
        Assert.Equal(0, (await Engine(h).Run(default)).Pushed);
        Assert.Equal(etag, google.Events[id].Etag);
        Assert.Equal(["RRULE:FREQ=DAILY;COUNT=3"], google.Events[id].Recurrence!);
    }

    [PlanningFact]
    public async Task EditingTheFieldsOfAnImportedSeriesNeverRewritesARuleThisAppDoesNotHold()
    {
        var google = new FakeGoogle();
        // The first has a part this app cannot repeat. The second only writes the same rule differently.
        google.Events["s1"] = google.AddEvent("s1", "Odd rule") with
        {
            Recurrence = ["RRULE:FREQ=MONTHLY;BYSETPOS=1;BYDAY=MO", "EXDATE:20270111T150000Z"],
        };
        google.Events["s2"] = google.AddEvent("s2", "Same rule") with
        {
            Recurrence = ["RRULE:FREQ=WEEKLY;WKST=SU;BYDAY=MO"],
        };
        using var h = Start(database, google);
        await Engine(h).Run(default);

        foreach (var title in new[] { "Odd rule", "Same rule" })
        {
            var row = await EventRow(h, title);
            await h.Get<IEventPatchService>()
                .Patch(
                    row.Id.ToString("D"),
                    new EventPatchDto
                    {
                        Etag = (await h.Calendar.Get(row.Id.ToString("N"), default)).Etag,
                        Scope = "series",
                        Title = title + ", renamed",
                    },
                    default
                );
        }
        var run = await Engine(h).Run(default);
        Assert.Equal((2, 0), (run.Pushed, run.Conflicts));
        Assert.Equal("Odd rule, renamed", google.Events["s1"].Summary);
        Assert.Equal(
            ["RRULE:FREQ=MONTHLY;BYSETPOS=1;BYDAY=MO", "EXDATE:20270111T150000Z"],
            google.Events["s1"].Recurrence!
        );
        Assert.Equal("Same rule, renamed", google.Events["s2"].Summary);
        Assert.Equal(["RRULE:FREQ=WEEKLY;WKST=SU;BYDAY=MO"], google.Events["s2"].Recurrence!);
    }

    [PlanningFact]
    public async Task AnOccurrenceChangedOrCancelledHereBecomesAnExceptionInGoogleOnce()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        var series = await h.Calendar.Create(Weekly(NewId(), count: 4), default);
        await Engine(h).Run(default);

        var occurrences = (await h.Calendar.List(Monday, Monday.AddDays(28), Zone, default)).Events;
        var second = occurrences[1];
        var third = occurrences[2];
        await h.Calendar.Update(
            second.Id,
            new(
                second.Etag,
                second.Id,
                "Standup (moved)",
                "",
                Zone,
                StartUtc: second.StartUtc!.Value.AddHours(2),
                EndUtc: second.EndUtc!.Value.AddHours(2)
            ),
            default
        );
        await h.Calendar.Delete(third.Id, third.Etag, default);

        var run = await Engine(h).Run(default);
        Assert.Equal((2, 0), (run.Pushed, run.Conflicts));
        // Google names an occurrence by its series and original start, which is the ID used here too.
        Assert.Equal("Standup (moved)", google.Events[second.Id].Summary);
        Assert.Equal(series, google.Events[second.Id].RecurringEventId);
        Assert.Equal("cancelled", google.Events[third.Id].Status);
        await using var db = h.Db();
        var exceptions = await db
            .Events.Where(row => row.UserId == h.User.UserId && row.SeriesId != null)
            .ToArrayAsync();
        Assert.All(exceptions, row => Assert.Equal(SyncStates.Synced, row.SyncState));
        Assert.Equal(new[] { second.Id, third.Id }.Order(), exceptions.Select(row => row.GoogleId!).Order());

        // Nothing is created again, and the pull that follows keeps both exceptions.
        Assert.Equal(0, (await Engine(h).Run(default)).Pushed);
        Assert.Equal(
            2,
            await db.Events.CountAsync(row => row.UserId == h.User.UserId && row.SeriesId != null)
        );
    }

    [PlanningFact]
    public async Task AnExceptionWaitsWhileItsSeriesIsNotInGoogleYet()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        await h.Calendar.Create(Weekly(NewId(), count: 4), default);
        var occurrences = (await h.Calendar.List(Monday, Monday.AddDays(28), Zone, default)).Events;
        await h.Calendar.Delete(occurrences[1].Id, occurrences[1].Etag, default);
        // The series create fails once. Its exception must wait and then follow it.
        google.Failures.Enqueue(new ApiErrorException("google_calendar_busy", 503));

        var first = await Engine(h).Run(default);
        Assert.Equal((0, 1), (first.Pushed, first.Retrying));
        Assert.Empty(google.Events);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(2, (await Engine(h).Run(default)).Pushed);
        Assert.Equal("cancelled", google.Events[occurrences[1].Id].Status);
    }

    [PlanningFact]
    public async Task ASeriesRuleThisAppCannotParseIsRefusedAsAConflictInsteadOfBeingSent()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        var id = await h.Calendar.Create(Weekly(NewId(), count: 4), default);
        await using (var db = h.Db())
        {
            var row = await db.Events.FirstAsync(item =>
                item.UserId == h.User.UserId && item.Id == Guid.Parse(id)
            );
            row.RecurrenceRule = "RRULE:FREQ=HOURLY;X-EVIL=1";
            await db.SaveChangesAsync();
        }

        var run = await Engine(h).Run(default);
        Assert.Equal((0, 1), (run.Pushed, run.Conflicts));
        Assert.Empty(google.Events);
        Assert.Equal("invalid_calendar_event", Assert.Single(await Engine(h).Conflicts(default)).Reason);
    }

    [Fact]
    public void TheRepeatRuleOfASeriesIsSetReplacedClearedOrLeftAloneByComparingWhatGoogleHolds()
    {
        GoogleEvent Series(params string[] lines) =>
            new FakeGoogle().AddEvent("s", "Series") with
            {
                Recurrence = lines,
            };
        string[]? Lines(System.Text.Json.Nodes.JsonObject body) =>
            body["recurrence"] is System.Text.Json.Nodes.JsonArray array
                ? array.Select(item => item!.GetValue<string>()).ToArray()
                : null;
        var held = Series("RRULE:FREQ=WEEKLY;BYDAY=MO", "EXDATE:20270111T150000Z");

        // The same rule written differently, and the same text, change nothing.
        var body = new System.Text.Json.Nodes.JsonObject();
        GoogleEventBody.Repeat(body, held, new("RRULE:FREQ=WEEKLY;BYDAY=MO"));
        Assert.Null(Lines(body));
        GoogleEventBody.Repeat(
            body,
            Series("RRULE:FREQ=WEEKLY;WKST=SU;BYDAY=MO"),
            new("RRULE:FREQ=WEEKLY;BYDAY=MO")
        );
        Assert.Null(Lines(body));

        // A new rule replaces only the RRULE line. A removed rule keeps the other lines.
        GoogleEventBody.Repeat(body, held, new("RRULE:FREQ=DAILY;COUNT=3"));
        Assert.Equal(["RRULE:FREQ=DAILY;COUNT=3", "EXDATE:20270111T150000Z"], Lines(body)!);
        body = new();
        GoogleEventBody.Repeat(body, held, new(null));
        Assert.Equal(["EXDATE:20270111T150000Z"], Lines(body)!);

        // An event that never repeated is not touched by a request to clear the rule.
        body = new();
        GoogleEventBody.Repeat(body, new FakeGoogle().AddEvent("one", "One"), new(null));
        Assert.Null(Lines(body));
    }

    [Fact]
    public void ARepeatRuleSentWithACreateReplacesTheTypedOptionsAndNeverMixesWithThem()
    {
        var id = NewId();
        var draft = new CalendarCreateRequestDto(
            id,
            "Series",
            "",
            Zone,
            StartUtc: Nine(Monday),
            EndUtc: Nine(Monday).AddHours(1)
        );
        var body = GoogleEventBody.Create(draft, "RRULE:FREQ=MONTHLY;BYDAY=-1FR");
        Assert.Equal("RRULE:FREQ=MONTHLY;BYDAY=-1FR", body["recurrence"]![0]!.GetValue<string>());
        Assert.Null(GoogleEventBody.Create(draft)["recurrence"]);
        Assert.Throws<ApiErrorException>(() =>
            GoogleEventBody.Create(draft with { Recurrence = "daily" }, "RRULE:FREQ=MONTHLY")
        );
    }

    [Theory]
    [InlineData(
        "RRULE:FREQ=WEEKLY;BYDAY=MO,WE;INTERVAL=2;COUNT=5",
        "RRULE:FREQ=WEEKLY;INTERVAL=2;COUNT=5;BYDAY=MO,WE"
    )]
    [InlineData("FREQ=MONTHLY;BYDAY=-1FR", "RRULE:FREQ=MONTHLY;BYDAY=-1FR")]
    [InlineData(
        "RRULE:FREQ=YEARLY;BYMONTH=3,9;BYMONTHDAY=1,-1",
        "RRULE:FREQ=YEARLY;BYMONTHDAY=1,-1;BYMONTH=3,9"
    )]
    [InlineData("RRULE:FREQ=DAILY;UNTIL=20271231", "RRULE:FREQ=DAILY;UNTIL=20271231")]
    [InlineData("RRULE:FREQ=DAILY;UNTIL=20271231T045959Z", "RRULE:FREQ=DAILY;UNTIL=20271231T045959Z")]
    [InlineData("RRULE:FREQ=WEEKLY;WKST=SU;BYDAY=MO", "RRULE:FREQ=WEEKLY;BYDAY=MO")]
    public void ARuleIsWrittenAgainFromItsParts(string stored, string expected)
    {
        var rule = RecurrenceRule.TryParse(stored);
        Assert.Equal(expected, rule!.ToRrule());
        Assert.Equal(expected, RecurrenceRule.TryParse(expected)!.ToRrule());
    }

    [Theory]
    [InlineData("RRULE:FREQ=HOURLY")]
    [InlineData("RRULE:FREQ=DAILY;BYSETPOS=1")]
    [InlineData("RRULE:FREQ=DAILY;COUNT=3;UNTIL=20271231")]
    [InlineData("RRULE:FREQ=DAILY\r\nEXDATE:20270101")]
    public void ARuleThisAppCannotRepeatIsNeverWritten(string stored) =>
        Assert.Null(RecurrenceRule.TryParse(stored));

    // ---- deleting task lists ----

    [PlanningFact]
    public async Task ADeletedListIsDeletedInGoogleAfterItsTasksWereDeleted()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "One", "list-b");
        google.AddTask("t2", "Two", "list-b");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        var work = await ListRow(h, "Work");
        await h.Get<ITaskListService>().Delete(work.Id.ToString("D"), null, true, default);

        google.Calls.Clear();
        var run = await Engine(h).Run(default);
        Assert.Equal(3, run.Pushed);
        Assert.DoesNotContain("list-b", google.Lists.Keys);
        Assert.Contains("list-a", google.Lists.Keys);
        Assert.Empty(google.Tasks);
        // Its tasks went first, then Google was asked whether the list was empty, then it was deleted.
        var deletes = google
            .Calls.Where(call => call.StartsWith("delete") || call.StartsWith("count"))
            .ToArray();
        Assert.Equal(["delete:t1", "delete:t2"], deletes[..2].Order().ToArray());
        Assert.Equal(["count-list:list-b", "delete-list:list-b"], deletes[2..]);
        Assert.Equal(SyncStates.Synced, (await ListRow(h, "Work")).SyncState);
        Assert.Empty(await Engine(h).Conflicts(default));
    }

    [PlanningFact]
    public async Task TheListDeleteWaitsForTasksThatAreStillRetrying()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "One", "list-b");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        await h.Get<ITaskListService>()
            .Delete((await ListRow(h, "Work")).Id.ToString("D"), null, true, default);
        google.Failures.Enqueue(new ApiErrorException("google_tasks_busy", 503));

        var first = await Engine(h).Run(default);
        Assert.Equal((0, 1, 0), (first.Pushed, first.Retrying, first.Conflicts));
        Assert.Contains("list-b", google.Lists.Keys);
        Assert.DoesNotContain(google.Calls, call => call.StartsWith("count-list"));

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(2, (await Engine(h).Run(default)).Pushed);
        Assert.DoesNotContain("list-b", google.Lists.Keys);
    }

    [PlanningFact]
    public async Task AListThatGoogleStillHoldsTasksInIsNotDeletedAndGoogleSChoiceBringsItBack()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Mine", "list-b");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        var work = await ListRow(h, "Work");
        await h.Get<ITaskListService>().Delete(work.Id.ToString("D"), null, true, default);
        // A task added at Google after the list was deleted here must not be deleted with it.
        google.AddTask("t9", "Added at Google", "list-b");

        var run = await Engine(h).Run(default);
        Assert.Equal(1, run.Conflicts);
        Assert.Contains("list-b", google.Lists.Keys);
        Assert.Equal(["t9"], google.Tasks.Keys.ToArray());
        var conflict = Assert.Single(await Engine(h).Conflicts(default));
        Assert.Equal(
            ("task_list", "Work", SyncEngine.ListNotEmpty),
            (conflict.Kind, conflict.Title, conflict.Reason)
        );
        Assert.True(conflict.Local!.Value.GetProperty("deleted").GetBoolean());
        Assert.Equal(1, conflict.Google!.Value.GetProperty("tasks").GetInt32());
        Assert.Equal(SyncStates.Conflict, (await ListRow(h, "Work")).SyncState);

        // Later runs leave it alone.
        google.Calls.Clear();
        await Engine(h).Run(default);
        Assert.DoesNotContain(google.Calls, call => call.StartsWith("delete-list"));

        await Engine(h).Resolve("task_list", work.Id.ToString("D"), "google", default);
        var back = await ListRow(h, "Work");
        Assert.Null(back.DeletedUtc);
        Assert.Equal(SyncStates.PendingPull, back.SyncState);
        await Engine(h).Run(default);
        Assert.Equal(SyncStates.Synced, (await ListRow(h, "Work")).SyncState);
        Assert.Equal(["t9"], google.Tasks.Keys.ToArray());
        Assert.Equal(back.Id, (await TaskRow(h, "Added at Google")).ListId);
        Assert.Empty(await Engine(h).Conflicts(default));
    }

    [PlanningFact]
    public async Task MineDeletesTheListAtGoogleWithTheTasksItStillHolds()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Mine", "list-b");
        using var h = Start(database, google);
        await Engine(h).Run(default);
        var work = await ListRow(h, "Work");
        await h.Get<ITaskListService>().Delete(work.Id.ToString("D"), null, true, default);
        google.AddTask("t9", "Added at Google", "list-b");
        await Engine(h).Run(default);
        Assert.Contains("list-b", google.Lists.Keys);

        await Engine(h).Resolve("task_list", work.Id.ToString("D"), "mine", default);
        await Engine(h).Run(default);
        Assert.DoesNotContain("list-b", google.Lists.Keys);
        Assert.Empty(google.Tasks);
        Assert.Equal(SyncStates.Synced, (await ListRow(h, "Work")).SyncState);
        Assert.Null(await Queue(h, work.Id));
    }

    [PlanningFact]
    public async Task AListGoogleRefusesToDeleteBecomesAConflictInsteadOfRetryingForever()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        await Engine(h).Run(default);
        var personal = await ListRow(h, "Personal");
        await h.Get<ITaskListService>().Delete(personal.Id.ToString("D"), null, false, default);
        // Google refuses to delete the default list.
        google.Failures.Enqueue(new ApiErrorException("invalid_google_task"));

        var run = await Engine(h).Run(default);
        Assert.Equal((0, 1, 0), (run.Pushed, run.Conflicts, run.Retrying));
        Assert.Equal("invalid_google_task", Assert.Single(await Engine(h).Conflicts(default)).Reason);
        Assert.Contains("list-a", google.Lists.Keys);
    }

    [PlanningFact]
    public async Task AListThatGoogleAlreadyDeletedIsSettledWithoutAnError()
    {
        var google = new FakeGoogle();
        using var h = Start(database, google);
        await Engine(h).Run(default);
        var personal = await ListRow(h, "Personal");
        await h.Get<ITaskListService>().Delete(personal.Id.ToString("D"), null, false, default);
        // Google no longer has the list when the delete arrives.
        google.Lists.Remove("list-a");

        var run = await Engine(h).Run(default);
        Assert.Equal(0, run.Conflicts);
        Assert.Equal(SyncStates.Synced, (await ListRow(h, "Personal")).SyncState);
    }
}
