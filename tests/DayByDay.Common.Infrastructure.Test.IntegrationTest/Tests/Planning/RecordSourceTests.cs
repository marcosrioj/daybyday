using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// One source makes one record. One conversation made nine events, because each create got an ID of its own and only the
// free text of the description said where it came from.
[Collection("planning")]
public sealed class RecordSourceTests(PlanningDatabase database)
{
    private const string Zone = "America/Toronto";
    private static readonly DateOnly Day = new(2026, 12, 24);
    private static readonly DateTimeOffset Noon = new(2026, 12, 24, 17, 0, 0, TimeSpan.Zero);

    private static TaskCreateRequestDto Task(
        string title = "Buy wine for the dinner",
        string? provider = null,
        string? id = null
    ) => new("@default", title, "", Day, false, Provider: provider, ExternalId: id);

    private static CalendarCreateRequestDto Event(
        string title = "Interview with Dana Lee",
        string? provider = null,
        string? id = null,
        DateTimeOffset? start = null
    ) =>
        new(
            Guid.NewGuid().ToString("N"),
            title,
            "",
            Zone,
            StartUtc: start ?? Noon,
            EndUtc: (start ?? Noon).AddHours(1),
            Provider: provider,
            ExternalId: id
        );

    private static async Task<TaskEntry[]> Tasks(PlanningHarness h)
    {
        await using var db = h.Db();
        return await db
            .Tasks.AsNoTracking()
            .Where(row => row.UserId == h.User.UserId && row.DeletedUtc == null)
            .OrderBy(row => row.Position)
            .ToArrayAsync();
    }

    private static async Task<EventEntry[]> Events(PlanningHarness h)
    {
        await using var db = h.Db();
        return await db
            .Events.AsNoTracking()
            .Where(row => row.UserId == h.User.UserId && row.DeletedUtc == null)
            .ToArrayAsync();
    }

    private PlanningHarness Synced(FakeGoogle google) =>
        new(database.Source!, configure: services => services.AddOnly(google));

    [PlanningFact]
    public async Task AnEmailMakesOneTaskAndOneEventWhateverTheyAreCalled()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await h.Tasks.Create(
            Task("Send Ana the lease", "gmail", "<a1@mail.example.test>"),
            default
        );
        var visit = await h.Calendar.Create(Event("Interview", "gmail", "a1@mail.example.test"), default);
        Assert.Equal(("gmail", "a1@mail.example.test"), Source(Assert.Single(await Tasks(h))));

        // Another language, another time and a Message-ID without its brackets are still the same email.
        Assert.Equal(
            task,
            await h.Tasks.Create(Task("Enviar o contrato à Ana", "Gmail", " a1@mail.example.test "), default)
        );
        Assert.Equal(
            visit,
            await h.Calendar.Create(
                Event("Entrevista", "gmail", "a1@mail.example.test", Noon.AddHours(2)),
                default
            )
        );
        Assert.Equal("Send Ana the lease", Assert.Single(await Tasks(h)).Title);
        Assert.Equal("Interview", Assert.Single(await Events(h)).Title);

        // The next email, the same ID in another calendar, and another user are new.
        await h.Tasks.Create(Task("Send Ana the lease", "gmail", "a2@mail.example.test"), default);
        await h.Calendar.Create(Event("Interview", "outlook-calendar", "a1@mail.example.test"), default);
        Assert.Equal(2, (await Tasks(h)).Length);
        Assert.Equal(2, (await Events(h)).Length);
        using var other = new PlanningHarness(database.Source!);
        Assert.NotEqual(
            task,
            await other.Tasks.Create(Task("Send Ana the lease", "gmail", "a1@mail.example.test"), default)
        );
        Assert.Single(await Tasks(other));
    }

    // An assistant copies events from calendars that DayByDay does not connect to, and their link is often only in the text.
    [PlanningFact]
    public async Task AnEventOfAnotherCalendarGetsItsMeetingLinkFromItsText()
    {
        using var h = new PlanningHarness(database.Source!);
        const string teams = "https://teams.microsoft.com/meet/5551234567?p=sample";
        const string given = "https://meeting.example.test/1";
        CalendarCreateRequestDto Call(string title, string? id) =>
            Event(title, id == null ? null : "outlook-calendar", id) with
            {
                Description = "Join: " + teams,
            };
        await h.Calendar.Create(Call("Copied", "AAMk1"), default);
        await h.Calendar.Create(Call("Named", "AAMk2") with { MeetingLink = given }, default);
        // A typed event holds what was typed.
        await h.Calendar.Create(Call("Typed", null), default);
        var links = (await Events(h)).ToDictionary(row => row.Title, row => row.MeetingLink);
        Assert.Equal((teams, given), (links["Copied"], links["Named"]));
        Assert.Null(links["Typed"]);
    }

    [PlanningFact]
    public async Task ATypedRequestIsKnownByItsTitleAndDate()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await h.Tasks.Create(Task("Comprar pão  para a ceia"), default);
        Assert.Equal(task, await h.Tasks.Create(Task(" comprar PAO para a ceia "), default));
        var visit = await h.Calendar.Create(Event("Reunião"), default);
        Assert.Equal(visit, await h.Calendar.Create(Event("reuniao"), default));

        // Another date, another time of the day and another list ask for something else.
        await h.Tasks.Create(Task("Comprar pão para a ceia") with { DueDate = Day.AddDays(1) }, default);
        var list = await h.Get<ITaskListService>().Create("Work", default);
        await h.Tasks.Create(Task("Comprar pão para a ceia") with { ListId = list }, default);
        await h.Calendar.Create(Event("Reunião", start: Noon.AddHours(3)), default);
        Assert.Equal(3, (await Tasks(h)).Length);
        Assert.Equal(2, (await Events(h)).Length);
        Assert.All(await Tasks(h), row => Assert.Equal("daybyday", row.Provider));
        Assert.All(await Tasks(h), row => Assert.Matches("^[0-9a-f]{64}$", row.ExternalId));
    }

    [PlanningFact]
    public async Task SubtasksOfDifferentTasksKeepTheirCommonTitle()
    {
        using var h = new PlanningHarness(database.Source!);
        var one = await h.Tasks.Create(Task("Website"), default);
        var two = await h.Tasks.Create(Task("Newsletter"), default);
        await h.Tasks.Create(Task("Review") with { ParentId = one }, default);
        await h.Tasks.Create(Task("Review") with { ParentId = two }, default);
        Assert.Equal(4, (await Tasks(h)).Length);
    }

    // A repeated title is a new request once the first one was done or says something else.
    [PlanningFact]
    public async Task ATypedRequestIsNewAgainAfterItsTaskWasCompletedOrRenamed()
    {
        using var h = new PlanningHarness(database.Source!);
        var first = await h.Tasks.Find(await h.Tasks.Create(Task("Buy milk"), default), default);
        await h.Tasks.SetCompletion(first.Id, new(first.Etag, first.ListId, first.DueDate, true), default);
        var second = await h.Tasks.Find(await h.Tasks.Create(Task("Buy milk"), default), default);
        Assert.NotEqual(first.Id, second.Id);
        Assert.False(second.Completed);

        await h.Patches.Patch(
            second.Id,
            new TaskPatchDto { Etag = second.Etag, Title = "Buy bread" },
            default
        );
        var third = await h.Tasks.Create(Task("Buy milk"), default);
        Assert.NotEqual(second.Id, third);
        Assert.Equal(third, await h.Tasks.Create(Task("Buy milk"), default));

        var visit = await h.Calendar.Get(await h.Calendar.Create(Event("Dentist"), default), default);
        await h.Get<IEventPatchService>()
            .Patch(visit.Id, new EventPatchDto { Etag = visit.Etag, Title = "Doctor" }, default);
        Assert.NotEqual(visit.Id, await h.Calendar.Create(Event("Dentist"), default));
    }

    // The work that an email asked for is done, so a late copy of the email must not ask for it again.
    [PlanningFact]
    public async Task ACompletedTaskStillStandsForItsEmail()
    {
        using var h = new PlanningHarness(database.Source!);
        var made = await h.Tasks.Find(
            await h.Tasks.Create(Task(provider: "gmail", id: "b1@example.test"), default),
            default
        );
        await h.Tasks.SetCompletion(made.Id, new(made.Etag, made.ListId, made.DueDate, true), default);
        Assert.Equal(
            made.Id,
            await h.Tasks.Create(Task("Another title", "gmail", "b1@example.test"), default)
        );
    }

    // A copy at the provider takes the place of the source in the row. The record is still the one of its email, of its
    // title and date, and of the event at the provider.
    [PlanningFact]
    public async Task ARepeatedCreateIsAnsweredAfterTheRecordWasCopiedToTheProvider()
    {
        var google = new FakeGoogle();
        using var h = Synced(google);
        var task = await h.Tasks.Create(Task("Send Ana the lease", "gmail", "s1@example.test"), default);
        var visit = await h.Calendar.Create(Event("Interview", "gmail", "s1@example.test"), default);
        var typed = await h.Tasks.Create(Task("Call the bank"), default);
        var lunch = await h.Calendar.Create(Event("Lunch", start: Noon.AddHours(4)), default);
        // The sync brings the first list of the provider later than the one that the tasks are in.
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Get<SyncEngine>().Run(default);
        Assert.All(await Tasks(h), row =>
            Assert.Equal(("google", true), (row.Provider, row.ExternalEtag != null))
        );
        Assert.All(await Events(h), row =>
            Assert.Equal(("google", true), (row.Provider, row.ExternalEtag != null))
        );

        Assert.Equal(task, await h.Tasks.Create(Task("Enviar", "gmail", "s1@example.test"), default));
        Assert.Equal(
            visit,
            await h.Calendar.Create(Event("Entrevista", "gmail", "s1@example.test"), default)
        );
        Assert.Equal(typed, await h.Tasks.Create(Task("Call the bank"), default));
        Assert.Equal(lunch, await h.Calendar.Create(Event("Lunch", start: Noon.AddHours(4)), default));
        var held = (await Events(h)).Single(row => row.Title == "Interview");
        Assert.Equal(visit, await h.Calendar.Create(Event("Other", "google", held.ExternalId), default));

        var made = google.Created.Count;
        await h.Get<SyncEngine>().Run(default);
        Assert.Equal(made, google.Created.Count);
        Assert.Equal(2, (await Tasks(h)).Length);
        Assert.Equal(2, (await Events(h)).Length);
    }

    // The source is not a link. A record that no provider holds is still created there, also after an edit.
    [PlanningFact]
    public async Task ARecordWithASourceIsCreatedAtTheProviderLikeAnyOther()
    {
        var google = new FakeGoogle { Connected = false };
        using var h = Synced(google);
        var task = await h.Tasks.Find(
            await h.Tasks.Create(Task("Send Ana the lease", "gmail", "t1@example.test"), default),
            default
        );
        await h.Patches.Patch(
            task.Id,
            new TaskPatchDto { Etag = task.Etag, Title = "Send the lease" },
            default
        );
        var visit = await h.Calendar.Get(
            await h.Calendar.Create(Event("Interview", "outlook-calendar", "AAMkAG="), default),
            default
        );
        await h.Get<IEventPatchService>()
            .Patch(visit.Id, new EventPatchDto { Etag = visit.Etag, Title = "Second interview" }, default);
        Assert.Equal(SyncStates.LocalOnly, Assert.Single(await Tasks(h)).SyncState);
        Assert.Equal(SyncStates.LocalOnly, Assert.Single(await Events(h)).SyncState);

        google.Connected = true;
        await h.Get<SyncEngine>().Run(default);
        Assert.Contains("task:Send the lease", google.Created);
        Assert.Equal("Second interview", Assert.Single(google.Events.Values).Summary);
        Assert.Equal(SyncStates.Synced, Assert.Single(await Tasks(h)).SyncState);
        Assert.Equal(SyncStates.Synced, Assert.Single(await Events(h)).SyncState);
    }

    // An assistant can copy an event from the connected calendar before the first sync brings it.
    [PlanningFact]
    public async Task ARecordMadeFromTheProvidersOwnCopyIsLinkedToIt()
    {
        var google = new FakeGoogle();
        google.AddEvent("event1", "Team lunch");
        google.AddTask("task1", "Pay the rent");
        using var h = Synced(google);
        var visit = await h.Calendar.Create(Event("Almoço da equipe", "google", "event1"), default);
        var task = await h.Tasks.Create(Task("Pagar o aluguel", "google", "task1"), default);

        await h.Get<SyncEngine>().Run(default);
        var row = Assert.Single(await Events(h));
        Assert.Equal((visit, "Team lunch"), (row.Id.ToString("N"), row.Title));
        Assert.Equal(SyncStates.Synced, row.SyncState);
        Assert.Equal(task, Assert.Single(await Tasks(h)).Id.ToString("D"));
        Assert.Single(google.Events);
        Assert.Single(google.Tasks);

        // Deleted here, the copy at the provider keeps the ID, so a new record goes without a source.
        var current = await h.Calendar.Get(visit, default);
        await h.Calendar.Delete(current.Id, current.Etag, default);
        var again = await h.Calendar.Create(Event("Team lunch again", "google", "event1"), default);
        Assert.NotEqual(visit, again);
        Assert.Null(Assert.Single(await Events(h)).Provider);
        Assert.Equal(again, await h.Calendar.Create(Event("Team lunch", "google", "event1"), default));
    }

    [PlanningFact]
    public async Task ADeletedRecordLetsItsSourceMakeAnotherOne()
    {
        var google = new FakeGoogle();
        using var h = Synced(google);
        var history = h.Get<IRecordHistoryService>();
        var first = await h.Tasks.Find(
            await h.Tasks.Create(Task(provider: "gmail", id: "c1@example.test"), default),
            default
        );
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Tasks.Delete(first.Id, first.ListId, first.Etag, default);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        // An undo with nothing in its place brings the source back too.
        await history.Undo("task", first.Id, null, default);
        Assert.Equal(first.Id, await h.Tasks.Create(Task(provider: "gmail", id: "c1@example.test"), default));

        var current = await h.Tasks.Find(first.Id, default);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Tasks.Delete(current.Id, current.ListId, current.Etag, default);
        var second = await h.Tasks.Create(Task(provider: "gmail", id: "c1@example.test"), default);
        Assert.NotEqual(first.Id, second);
        Assert.Equal(("gmail", "c1@example.test"), Source(Assert.Single(await Tasks(h))));

        // The second one is known by the email as well, before and after the sync.
        Assert.Equal(second, await h.Tasks.Create(Task(provider: "gmail", id: "c1@example.test"), default));
        await h.Get<SyncEngine>().Run(default);
        Assert.Equal(second, await h.Tasks.Create(Task(provider: "gmail", id: "c1@example.test"), default));

        // An undo of the first delete is a choice of the user, so both are there.
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await history.Undo("task", first.Id, null, default);
        Assert.Equal(2, (await Tasks(h)).Length);
    }

    // Without a limit nothing makes the creates wait for each other, so only the database can refuse the second one.
    // Which of these refuses the second create depends on the order in which the database writes the rows.
    [Theory]
    [InlineData("tasks_external", true)]
    [InlineData("events_external", true)]
    [InlineData("tasks_pkey", true)]
    [InlineData("events_pkey", true)]
    [InlineData("record_versions_record", true)]
    [InlineData("task_items_key", false)]
    public void ARefusedSecondCreateIsRecognized(string constraint, bool refused) =>
        Assert.Equal(
            refused,
            SourceRows.Refused(
                new DbUpdateException(
                    "",
                    new Npgsql.PostgresException("", "ERROR", "ERROR", "23505", constraintName: constraint)
                )
            )
        );

    [PlanningFact]
    public async Task CreatesThatArriveTogetherMakeOneRecord()
    {
        var user = Guid.NewGuid();
        var each = Enumerable
            .Range(0, 8)
            .Select(_ => new PlanningHarness(database.Source!, user, configure: services =>
                services.AddSingleton(new UserLimits { Tasks = 0, Events = 0 })
            ))
            .ToArray();
        try
        {
            var list = await each[0].Get<ITaskListService>().Create("Inbox", default);
            await each[0].Calendar.Create(Event("Lunch", start: Noon.AddHours(5)), default);
            var named = await System.Threading.Tasks.Task.WhenAll(
                each.Select(h =>
                    h.Tasks.Create(
                        Task(provider: "gmail", id: "d1@example.test") with
                        {
                            ListId = list,
                        },
                        default
                    )
                )
            );
            var typed = await System.Threading.Tasks.Task.WhenAll(
                each.Select(h => h.Tasks.Create(Task("Call the bank") with { ListId = list }, default))
            );
            var events = await System.Threading.Tasks.Task.WhenAll(
                each.Select(h => h.Calendar.Create(Event(provider: "gmail", id: "d1@example.test"), default))
            );
            var visits = await System.Threading.Tasks.Task.WhenAll(
                each.Select(h => h.Calendar.Create(Event("Dentist"), default))
            );
            Assert.Single(named.Distinct());
            Assert.Single(typed.Distinct());
            Assert.Single(events.Distinct());
            Assert.Single(visits.Distinct());
            Assert.Equal(2, (await Tasks(each[0])).Length);
            Assert.Equal(3, (await Events(each[0])).Length);
        }
        finally
        {
            foreach (var h in each)
            {
                h.Dispose();
            }
        }
    }

    // The limit counts new records. A repeated create takes no place, so it is answered at the limit too.
    [PlanningFact]
    public async Task ARepeatedCreateIsAnsweredAtTheLimit()
    {
        using var h = new PlanningHarness(database.Source!, configure: services =>
            services.AddSingleton(new UserLimits { Tasks = 1, Events = 1 })
        );
        var task = await h.Tasks.Create(Task(), default);
        var visit = await h.Calendar.Create(Event(), default);
        Assert.Equal(task, await h.Tasks.Create(Task(), default));
        Assert.Equal(visit, await h.Calendar.Create(Event(), default));
        Assert.Equal(
            "task_limit",
            (
                await Assert.ThrowsAsync<ApiErrorException>(() => h.Tasks.Create(Task("Another"), default))
            ).Message
        );
        Assert.Equal(
            "event_limit",
            (
                await Assert.ThrowsAsync<ApiErrorException>(() =>
                    h.Calendar.Create(Event("Another"), default)
                )
            ).Message
        );
    }

    [PlanningFact]
    public async Task ACallerLearnsThatNothingWasCreated()
    {
        using var h = new PlanningHarness(database.Source!);
        var http = new DefaultHttpContext();
        h.Get<IHttpContextAccessor>().HttpContext = http;
        var id = await h.Tasks.Create(Task(provider: "gmail", id: "e1@example.test"), default);
        Assert.False(http.Response.Headers.ContainsKey(OperationContext.ExistingHeader));
        var entry = Assert.Single(h.Log.Entries);
        Assert.Equal("task_create", entry.Action);
        Assert.Equal(new FieldChange("Source", null, "gmail: e1@example.test"), Assert.Single(entry.Changes));

        await h.Tasks.Create(Task(provider: "gmail", id: "e1@example.test"), default);
        Assert.Equal("true", http.Response.Headers[OperationContext.ExistingHeader]);
        Assert.Equal(id, http.Items[OperationContext.ExistingKey]);
        Assert.Single(h.Log.Entries);

        var batch = await h.Tasks.CreateBatch(
            [new(Task(provider: "gmail", id: "e1@example.test")), new(Task("Something new"))],
            default
        );
        Assert.Equal([true, null], batch.Select(item => item.Existing));
        Assert.Equal(id, batch[0].Id);
        Assert.All(batch, item => Assert.True(item.Ok));
    }

    [PlanningFact]
    public async Task ASourceNeedsAProviderAndAnId()
    {
        using var h = new PlanningHarness(database.Source!);
        (string? Provider, string? Id, string Field)[] refused =
        [
            ("gmail", null, "externalId"),
            ("gmail", " <> ", "externalId"),
            ("gmail", "a\nb", "externalId"),
            ("gmail", new string('a', 257), "externalId"),
            (null, "a1", "provider"),
            ("outlook calendar", "a1", "provider"),
            ("outlook-calendars", "a1", "provider"),
            // The name that typed requests use is not a caller's to give.
            ("daybyday", "a1", "provider"),
        ];
        foreach (var (provider, id, field) in refused)
        {
            var task = await Assert.ThrowsAsync<ApiErrorException>(() =>
                h.Tasks.Create(Task(provider: provider, id: id), default)
            );
            Assert.Equal(("invalid_task", field), (task.Message, task.Details!["field"]));
            var visit = await Assert.ThrowsAsync<ApiErrorException>(() =>
                h.Calendar.Create(Event(provider: provider, id: id), default)
            );
            Assert.Equal(("invalid_calendar_event", field), (visit.Message, visit.Details!["field"]));
        }
        Assert.Empty(await Tasks(h));
        Assert.Empty(await Events(h));
        await h.Tasks.Create(Task(provider: "outlook-calendar", id: new string('a', 256)), default);
        Assert.Single(await Tasks(h));
    }

    // The ID of a record is all that ties it to its source once the provider's copy took the columns over.
    [Fact]
    public void TheIdsOfASourceAreStableAndBelongToOneUserAndKind()
    {
        var user = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var source = new RecordSource("gmail", "f1@example.test");
        var ids = source.Ids(user, "task");
        Assert.Equal(ids, source.Ids(user, "task"));
        Assert.Equal(4, ids.Distinct().Count());
        Guid[][] others =
        [
            source.Ids(user, "event"),
            source.Ids(Guid.NewGuid(), "task"),
            new RecordSource("yahoo", "f1@example.test").Ids(user, "task"),
            new RecordSource("gmail", "f2@example.test").Ids(user, "task"),
        ];
        Assert.All(others, other => Assert.Empty(other.Intersect(ids)));
    }

    private static (string?, string?) Source(TaskEntry row) => (row.Provider, row.ExternalId);
}
