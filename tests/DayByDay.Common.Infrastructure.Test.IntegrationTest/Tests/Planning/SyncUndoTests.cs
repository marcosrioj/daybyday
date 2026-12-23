using System.Text.Json;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// Deletions that the sync has already sent, and what an undo makes of them. The provider deleted its copies too, so the
// next run brings the records back there and asks the user nothing.
[Collection("planning")]
public sealed class SyncUndoTests(PlanningDatabase database)
{
    private static readonly DateOnly Monday = new(2027, 3, 8);
    private static readonly DateTimeOffset Nine = new(Monday, new(9, 0), TimeSpan.Zero);

    private PlanningHarness Start(FakeGoogle google) =>
        new(database.Source!, configure: services => services.AddOnly(google));

    private static CalendarCreateRequestDto Event(string title, string recurrence = "none") =>
        new(
            Guid.NewGuid().ToString("N"),
            title,
            "",
            "UTC",
            StartUtc: Nine,
            EndUtc: Nine.AddHours(1),
            Recurrence: recurrence,
            RecurrenceCount: recurrence == "none" ? null : 4
        );

    private static async Task<CalendarEventDto[]> Dates(PlanningHarness h) =>
        (await h.Calendar.List(Monday, Monday.AddDays(28), "UTC", default)).Events;

    // Each step gets a time of its own, because an undo takes the latest one.
    private static Task Rename(PlanningHarness h, CalendarEventDto item, string title)
    {
        h.Clock.Advance(TimeSpan.FromSeconds(1));
        return h.Get<IEventPatchService>()
            .Patch(item.Id, new EventPatchDto { Etag = item.Etag, Title = title }, default);
    }

    private static async Task Delete(PlanningHarness h, params CalendarEventDto[] events)
    {
        h.Clock.Advance(TimeSpan.FromSeconds(1));
        var items = events.Select(item => new CalendarBatchDeleteItemDto(item.Id, item.Etag)).ToArray();
        Assert.All(await h.Calendar.DeleteBatch(items, default), result => Assert.True(result.Ok));
    }

    private static async Task Delete(PlanningHarness h, params TaskDto[] tasks)
    {
        h.Clock.Advance(TimeSpan.FromSeconds(1));
        var items = tasks.Select(task => new TaskBatchDeleteItemDto(task.Id, task.ListId, task.Etag));
        Assert.All(await h.Tasks.DeleteBatch(items.ToArray(), default), result => Assert.True(result.Ok));
    }

    private static Task<UndoResultDto> Undo(PlanningHarness h, string kind) =>
        h.Get<IRecordHistoryService>().Undo(kind, null, null, default);

    // The state of an event at the provider and its title there.
    private static (string?, string?) At(FakeGoogle google, string id) =>
        (google.Events[id].Status, google.Events[id].Summary);

    [PlanningFact]
    public async Task DeletedTasksComeBackWithTheirSubtasksAndLinks()
    {
        var google = new FakeGoogle();
        var mail = new TaskLinkDto("email", "Message", "https://mail.google.com/mail/fixture");
        google.Tasks["t1"] = google.AddTask("t1", "Plan the trip") with { Links = [mail] };
        google.Tasks["t2"] = google.AddTask("t2", "Book the flight") with { ParentId = "t1" };
        google.AddTask("t3", "Water the plants", "list-b");
        using var h = Start(google);
        await h.RunSync();
        var before = (await h.Tasks.List(default)).Tasks;
        await Delete(h, before.Where(task => task.ParentId == null).ToArray());

        // The subtask goes with its task, here and there, which leaves nothing to settle.
        var sent = await h.RunSync();
        Assert.Equal((3, 0), (sent.Pushed, sent.Conflicts));
        Assert.Empty(google.Tasks);

        await Undo(h, "task");
        Assert.True(await h.SyncDue());
        var back = await h.RunSync();
        Assert.Equal((3, 0), (back.Pushed, back.Conflicts));
        Assert.DoesNotContain(back.Notes, note => note.Contains("no longer in"));
        var trip = google.Tasks.Values.Single(task => task.Title == "Plan the trip");
        Assert.Equal(trip.Id, google.Tasks.Values.Single(task => task.Title == "Book the flight").ParentId);
        Assert.Equal("list-b", google.Tasks.Values.Single(task => task.Title == "Water the plants").ListId);

        // A new task there cannot have the link to its email, so the one here stays.
        var next = await h.RunSync();
        Assert.Equal((0, 0), (next.Pushed, next.Updated));
        var after = (await h.Tasks.List(default)).Tasks;
        Assert.Equal(
            before.Select(task => (task.Id, task.Title, task.ParentId)).Order(),
            after.Select(task => (task.Id, task.Title, task.ParentId)).Order()
        );
        Assert.Equal(mail, Assert.Single(after.Single(task => task.Title == "Plan the trip").Links));
        Assert.All(after, task => Assert.Equal(SyncStates.Synced, task.SyncState));
    }

    // Its task stays deleted, so there is nothing that the subtask could wait for.
    [PlanningFact]
    public async Task ASubtaskThatComesBackWithoutItsTaskIsCreatedAtTheTopLevel()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Plan the trip");
        google.Tasks["t2"] = google.AddTask("t2", "Book the flight") with { ParentId = "t1" };
        using var h = Start(google);
        await h.RunSync();
        var subtask = (await h.Tasks.List(default)).Tasks.Single(task => task.ParentId != null);
        await Delete(h, subtask);
        await Delete(h, (await h.Tasks.List(default)).Tasks.Single());
        await h.RunSync();
        Assert.Empty(google.Tasks);

        await h.Get<IRecordHistoryService>().Undo("task", subtask.Id, null, default);
        Assert.True(await h.SyncDue());
        var run = await h.RunSync();
        Assert.Equal((1, 0), (run.Pushed, run.Conflicts));
        var back = Assert.Single(google.Tasks.Values);
        Assert.Equal(("Book the flight", null), (back.Title, back.ParentId));
        Assert.False(await h.SyncDue());
    }

    // The provider may already have the completion and the task of the next date, or neither.
    [PlanningFact]
    public async Task TheUndoOfACompletedRepeatingTaskLeavesOneOpenDateAtTheProvider()
    {
        foreach (var sent in new[] { true, false })
        {
            var google = new FakeGoogle();
            using var h = Start(google);
            await h.RunSync();
            var list = (await h.Tasks.List(default)).Lists.Single(row => row.Title == "Personal").Id;
            var weekly = new TaskCreateRequestDto(list, "Water the plants", "", Monday, false)
            {
                Recurrence = "RRULE:FREQ=WEEKLY",
            };
            await h.Tasks.Create(weekly, default);
            await h.RunSync();
            (DateOnly?, bool)[] AtProvider() =>
                google.Tasks.Values.Select(task => (task.DueDate, task.Completed)).Order().ToArray();
            Assert.Equal([(Monday, false)], AtProvider());

            var task = Assert.Single((await h.Tasks.List(default)).Tasks);
            h.Clock.Advance(TimeSpan.FromSeconds(1));
            await h.Tasks.SetCompletion(task.Id, new(task.Etag, list, Monday, true), default);
            if (sent)
            {
                Assert.Equal(2, (await h.RunSync()).Pushed);
                Assert.Equal([(Monday, true), (Monday.AddDays(7), false)], AtProvider());
            }
            await Undo(h, "task");
            Assert.Equal(0, (await h.RunSync()).Conflicts);
            Assert.Equal([(Monday, false)], AtProvider());
            Assert.Equal(Monday, Assert.Single((await h.Tasks.List(default)).Tasks).DueDate);
            Assert.False(await h.SyncDue());
        }
    }

    // A new event would have no guests, and an ID cannot be used twice. The deleted one is still there and comes back.
    [PlanningFact]
    public async Task DeletedEventsComeBackAsTheSameOnesWithTheirGuests()
    {
        var google = new FakeGoogle();
        google.Events["meeting"] = google.AddEvent("meeting", "Planning") with
        {
            Attendees = [JsonSerializer.SerializeToElement(new { email = "guest@example.test" })],
            Start = new(null, Nine, "UTC"),
            End = new(null, Nine.AddHours(1), "UTC"),
        };
        using var h = Start(google);
        var made = await h.Calendar.Create(Event("Dentist"), default);
        await h.RunSync();
        await Delete(h, await Dates(h));
        await h.RunSync();
        Assert.All(google.Events.Values, item => Assert.Equal("cancelled", item.Status));

        await Undo(h, "event");
        Assert.True(await h.SyncDue());
        var back = await h.RunSync();
        Assert.Equal((2, 0), (back.Pushed, back.Conflicts));
        Assert.Equal(2, google.Events.Count);
        Assert.Equal(("confirmed", "Planning"), At(google, "meeting"));
        Assert.Single(google.Events["meeting"].Attendees!);
        Assert.Equal(("confirmed", "Dentist"), At(google, made));
        Assert.Equal((0, 0), ((await h.RunSync()).Pushed, (await h.SyncConflicts()).Length));
        Assert.Equal(["Dentist", "Planning"], (await Dates(h)).Select(item => item.Title));
    }

    [PlanningFact]
    public async Task ADeletedEventThatTheProviderNoLongerKeepsIsCreatedAgain()
    {
        var google = new FakeGoogle();
        google.AddEvent("meeting", "Planning");
        using var h = Start(google);
        await h.RunSync();
        var item = Assert.Single(
            (await h.Calendar.List(new(2026, 12, 20), new(2026, 12, 25), "UTC", default)).Events
        );
        await Delete(h, item);
        await h.RunSync();
        google.Events.Clear();

        await Undo(h, "event");
        var back = await h.RunSync();
        Assert.Equal((1, 0), (back.Pushed, back.Conflicts));
        Assert.Equal("Planning", Assert.Single(google.Events.Values).Summary);
    }

    [PlanningFact]
    public async Task ADeletedSeriesComesBackWithItsChangedAndItsDeletedDates()
    {
        var google = new FakeGoogle();
        using var h = Start(google);
        var series = await h.Calendar.Create(Event("Standup", "weekly"), default);
        await h.RunSync();
        var dates = await Dates(h);
        await Rename(h, dates[1], "Standup, moved");
        await Delete(h, dates[2]);
        await h.RunSync();
        var before = await Dates(h);

        await Delete(h, await h.Calendar.Get(series, default));
        Assert.Equal(0, (await h.RunSync()).Conflicts);
        Assert.Empty(await Dates(h));
        Assert.All(google.Events.Values, item => Assert.Equal("cancelled", item.Status));

        await Undo(h, "event");
        Assert.Equal(0, (await h.RunSync()).Conflicts);
        Assert.Equal(
            before.Select(item => (item.Id, item.Title)),
            (await Dates(h)).Select(item => (item.Id, item.Title))
        );
        Assert.Equal(("confirmed", "Standup"), At(google, series));
        Assert.Equal(["RRULE:FREQ=WEEKLY;COUNT=4"], google.Events[series].Recurrence!);
        Assert.Equal(("confirmed", "Standup, moved"), At(google, dates[1].Id));
        Assert.Equal("cancelled", google.Events[dates[2].Id].Status);
        Assert.Equal((0, 0), ((await h.RunSync()).Pushed, (await h.SyncConflicts()).Length));
    }

    // The provider keeps a deleted date of a series as a cancelled one. The read after the deletion brings its new
    // version here, and an undo works before and after that read.
    [PlanningFact]
    public async Task DeletedDatesOfASeriesComeBack()
    {
        foreach (var read in new[] { false, true })
        {
            var google = new FakeGoogle();
            using var h = Start(google);
            await h.Calendar.Create(Event("Standup", "weekly"), default);
            await h.RunSync();
            await Rename(h, (await Dates(h))[1], "Standup, moved");
            await h.RunSync();
            var before = await Dates(h);
            // One date that was changed earlier and one that never was.
            await Delete(h, before[1], before[2]);
            Assert.Equal(0, (await h.RunSync()).Conflicts);
            Assert.Equal("cancelled", google.Events[before[1].Id].Status);
            Assert.Equal("cancelled", google.Events[before[2].Id].Status);
            if (read)
            {
                Assert.Equal(0, (await h.RunSync()).Updated);
            }

            await Undo(h, "event");
            var back = await h.RunSync();
            Assert.Equal((2, 0), (back.Pushed, back.Conflicts));
            Assert.Equal(
                before.Select(item => (item.Id, item.Title)),
                (await Dates(h)).Select(item => (item.Id, item.Title))
            );
            Assert.Equal(("confirmed", "Standup, moved"), At(google, before[1].Id));
            Assert.Equal(("confirmed", "Standup"), At(google, before[2].Id));
            Assert.Equal((0, 0), ((await h.RunSync()).Pushed, (await h.SyncConflicts()).Length));
        }
    }

    // The provider cannot forget that a date was changed, and deleting its copy would cancel the date.
    [PlanningFact]
    public async Task UndoingTheFirstChangeOfADateKeepsTheDateAtTheProvider()
    {
        var google = new FakeGoogle();
        using var h = Start(google);
        await h.Calendar.Create(Event("Standup", "weekly"), default);
        await h.RunSync();
        var date = (await Dates(h))[1];
        await Rename(h, date, "Standup, moved");
        await h.RunSync();

        await Undo(h, "event");
        await h.RunSync();
        Assert.Equal(("confirmed", "Standup"), At(google, date.Id));
        Assert.All(await Dates(h), item => Assert.Equal("Standup", item.Title));
        Assert.Equal(4, (await Dates(h)).Length);
        Assert.Empty(await h.SyncConflicts());
    }

    [PlanningFact]
    public async Task AnUndoWhileTheDeletionIsSentIsKept()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Water the plants");
        using var h = Start(google);
        var made = await h.Calendar.Create(Event("Dentist"), default);
        await h.RunSync();
        await Delete(h, (await h.Tasks.List(default)).Tasks);
        await Delete(h, await Dates(h));
        google.OnPush = id => Undo(h, id == "t1" ? "task" : "event").GetAwaiter().GetResult();
        await h.RunSync();
        Assert.DoesNotContain("t1", google.Tasks.Keys);
        Assert.Equal("cancelled", google.Events[made].Status);

        google.OnPush = null;
        Assert.True(await h.SyncDue());
        Assert.Equal(0, (await h.RunSync()).Conflicts);
        Assert.Equal("Water the plants", Assert.Single(google.Tasks.Values).Title);
        Assert.Equal(("confirmed", "Dentist"), At(google, made));
    }

    [PlanningFact]
    public async Task ARecordDeletedOnBothSidesLeavesNothingToSettle()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Water the plants");
        using var h = Start(google);
        var made = await h.Calendar.Create(Event("Dentist"), default);
        await h.RunSync();
        await Delete(h, (await h.Tasks.List(default)).Tasks);
        await Delete(h, await Dates(h));
        google.Tasks.Clear();
        google.Cancel(google.Events[made]);

        Assert.Equal(0, (await h.RunSync()).Conflicts);
        Assert.False(await h.SyncDue());
        await using var db = h.Db();
        Assert.All(await db.Tasks.Where(row => row.UserId == h.User.UserId).ToArrayAsync(), row =>
            Assert.Equal(SyncStates.Synced, row.SyncState)
        );
        Assert.All(await db.Events.Where(row => row.UserId == h.User.UserId).ToArrayAsync(), row =>
            Assert.Equal(SyncStates.Synced, row.SyncState)
        );
    }

    private static async Task Settle(PlanningHarness h, string keep)
    {
        foreach (var conflict in await h.SyncConflicts())
        {
            Assert.True(await h.Sync.Resolve(conflict.Kind, conflict.Id, keep, default));
        }
    }

    // A record that changed at the provider while it was deleted here.
    [PlanningFact]
    public async Task TheProvidersVersionOfADeletedRecordBringsItBack()
    {
        var google = new FakeGoogle();
        google.AddTask("t1", "Water the plants");
        using var h = Start(google);
        var dentist = await h.Calendar.Create(Event("Dentist"), default);
        var standup = await h.Calendar.Create(Event("Standup", "weekly"), default);
        await h.RunSync();
        await Rename(h, (await Dates(h)).Last(), "Standup, moved");
        await h.RunSync();
        var before = await Dates(h);
        await Delete(h, (await h.Tasks.List(default)).Tasks);
        await Delete(h, await h.Calendar.Get(dentist, default), await h.Calendar.Get(standup, default));
        google.Edit("t1", "Water the garden");
        foreach (var id in new[] { dentist, standup })
        {
            google.Events[id] = google.Events[id] with { Location = "Room 4", Etag = google.NextEtag() };
        }
        Assert.Equal(3, (await h.RunSync()).Conflicts);

        await Settle(h, "theirs");
        Assert.Equal(0, (await h.RunSync()).Conflicts);
        Assert.Equal("Water the garden", Assert.Single((await h.Tasks.List(default)).Tasks).Title);
        var after = await Dates(h);
        Assert.Equal(
            before.Select(item => (item.Id, item.Title)),
            after.Select(item => (item.Id, item.Title))
        );
        Assert.Equal("Room 4", after[0].Location);
        Assert.Equal((0, 0), ((await h.RunSync()).Pushed, (await h.SyncConflicts()).Length));
    }

    // One date of a series that changed on both sides between two runs, once it had changed before and once it had not.
    // The titles are what both sides hold after the choice, and no title is a deleted date.
    [PlanningFact]
    public async Task ADateChangedOnBothSidesIsOneConflict()
    {
        (string? Here, string? There, string? Keep, string? After)[] cases =
        [
            (null, null, null, null),
            ("Mine", "Theirs", "mine", "Mine"),
            ("Mine", "Theirs", "theirs", "Theirs"),
            ("Mine", null, "mine", "Mine"),
            ("Mine", null, "theirs", null),
            (null, "Theirs", "mine", null),
            (null, "Theirs", "theirs", "Theirs"),
        ];
        foreach (var known in new[] { false, true })
        {
            foreach (var (here, there, keep, after) in cases)
            {
                var google = new FakeGoogle();
                using var h = Start(google);
                await h.Calendar.Create(Event("Standup", "weekly"), default);
                await h.RunSync();
                if (known)
                {
                    await Rename(h, (await Dates(h))[1], "Changed before");
                    await h.RunSync();
                }
                var date = (await Dates(h))[1];
                await (here == null ? Delete(h, date) : Rename(h, date, here));
                var held = known ? google.Events[date.Id] : google.Date(date.Id);
                if (there == null)
                {
                    google.Cancel(held);
                }
                else
                {
                    google.Events[date.Id] = held with { Summary = there, Etag = google.NextEtag() };
                }

                Assert.Equal(keep == null ? 0 : 1, (await h.RunSync()).Conflicts);
                if (keep != null)
                {
                    var conflict = Assert.Single(await h.SyncConflicts());
                    Assert.Equal(there == null, conflict.Remote == null);
                    Assert.Equal(
                        there == null ? "calendar_event_missing" : "changed_both_sides",
                        conflict.Reason
                    );
                    await Settle(h, keep);
                    Assert.Equal(0, (await h.RunSync()).Conflicts);
                }
                Assert.Equal((after == null ? "cancelled" : "confirmed", after), At(google, date.Id));
                string?[] titles = ["Standup", after, "Standup", "Standup"];
                Assert.Equal(titles.OfType<string>(), (await Dates(h)).Select(item => item.Title));
                Assert.Equal((0, 0), ((await h.RunSync()).Pushed, (await h.SyncConflicts()).Length));
            }
        }
    }

    // The links are forgotten when the account changes, and the records are matched with what the account holds.
    [PlanningFact]
    public async Task TheChangedDatesOfASeriesAreMatchedAgainWithIt()
    {
        var google = new FakeGoogle();
        using var h = Start(google);
        await h.Calendar.Create(Event("Standup", "weekly"), default);
        await h.RunSync();
        await Rename(h, (await Dates(h))[1], "Standup, moved");
        await Delete(h, (await Dates(h))[2]);
        await h.RunSync();
        var before = await Dates(h);
        Assert.Equal(["Standup", "Standup, moved", "Standup"], before.Select(item => item.Title));

        google.Subject = "account-2";
        Assert.Equal(0, (await h.RunSync()).Conflicts);
        Assert.Equal(
            before.Select(item => (item.Id, item.Title)),
            (await Dates(h)).Select(item => (item.Id, item.Title))
        );
        Assert.Equal((0, 0), ((await h.RunSync()).Pushed, (await h.SyncConflicts()).Length));
        Assert.Equal(3, google.Events.Count);
    }

    // A new repeat rule makes the changed dates of a series follow the series again. Their copies at the provider are not
    // deleted, because that would cancel the dates there, and a date can change once more.
    [PlanningFact]
    public async Task ADateStaysAtTheProviderWhenItsSeriesGetsANewRule()
    {
        foreach (var waiting in new[] { false, true })
        {
            var google = new FakeGoogle();
            using var h = Start(google);
            var series = await h.Calendar.Create(Event("Standup", "weekly"), default);
            await h.RunSync();
            await Rename(h, (await Dates(h))[1], "Standup, moved");
            await h.RunSync();
            if (waiting)
            {
                await Rename(h, (await Dates(h))[1], "Standup, moved again");
            }
            var whole = await h.Calendar.Get(series, default);
            var rule = new EventPatchDto
            {
                Etag = whole.Etag,
                Scope = "series",
                Recurrence = "RRULE:FREQ=WEEKLY;COUNT=3",
            };
            await h.Get<IEventPatchService>().Patch(series, rule, default);
            Assert.Equal(0, (await h.RunSync()).Conflicts);
            var date = (await Dates(h))[1];
            Assert.Equal("confirmed", google.Events[date.Id].Status);

            await Rename(h, date, "Standup, online");
            Assert.Equal(0, (await h.RunSync()).Conflicts);
            Assert.Equal(("confirmed", "Standup, online"), At(google, date.Id));
            Assert.Equal(
                ["Standup", "Standup, online", "Standup"],
                (await Dates(h)).Select(item => item.Title)
            );
            Assert.Equal((0, 0), ((await h.RunSync()).Pushed, (await h.SyncConflicts()).Length));
        }
    }

    // The event has the ID that DayByDay gave it, and the provider keeps that ID for the deleted one.
    [PlanningFact]
    public async Task KeepingAnEventThatWasDeletedAtTheProviderBringsItBackThere()
    {
        var google = new FakeGoogle();
        using var h = Start(google);
        var made = await h.Calendar.Create(Event("Dentist"), default);
        await h.RunSync();
        await Rename(h, Assert.Single(await Dates(h)), "Dentist, moved");
        google.Cancel(google.Events[made]);
        Assert.Equal(1, (await h.RunSync()).Conflicts);

        Assert.True(await h.Sync.Resolve("event", Guid.Parse(made).ToString("D"), "mine", default));
        Assert.Equal(0, (await h.RunSync()).Conflicts);
        Assert.Equal(("confirmed", "Dentist, moved"), At(google, made));
    }
}
