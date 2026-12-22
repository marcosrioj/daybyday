using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

[Collection("planning")]
public sealed class LocalEventsTests(PlanningDatabase database)
{
    private const string Zone = "America/Toronto";
    private static readonly DateOnly Monday = new(2027, 3, 8);

    private static string NewId() => Guid.NewGuid().ToString("N");

    // 09:00 local in Toronto, one hour long.
    private static DateTimeOffset Nine(DateOnly day) =>
        new DateTimeOffset(
            day.ToDateTime(new TimeOnly(9, 0)),
            TimeZoneInfo.FindSystemTimeZoneById(Zone).GetUtcOffset(day.ToDateTime(new TimeOnly(9, 0)))
        ).ToUniversalTime();

    private static CalendarCreateRequestDto Weekly(string? id = null, int? count = null) =>
        new(
            id ?? NewId(),
            "Standup",
            "Daily notes",
            Zone,
            StartUtc: Nine(Monday),
            EndUtc: Nine(Monday).AddHours(1),
            Recurrence: "weekly",
            RecurrenceCount: count
        );

    private static async Task<CalendarEventDto[]> Week(PlanningHarness h, DateOnly from, int days = 28) =>
        (await h.Calendar.List(from, from.AddDays(days), Zone, CancellationToken.None)).Events;

    [PlanningFact]
    public async Task SingleAndAllDayEventsRoundTrip()
    {
        using var h = new PlanningHarness(database.Source!);
        var timedId = await h.Calendar.Create(
            new(
                NewId(),
                "Dentist",
                "",
                Zone,
                StartUtc: Nine(Monday),
                EndUtc: Nine(Monday).AddHours(1),
                Location: "Main St"
            ),
            CancellationToken.None
        );
        var dayId = await h.Calendar.Create(
            new(NewId(), "Holiday", "", Zone, DueDate: Monday.AddDays(2)),
            CancellationToken.None
        );

        var events = await Week(h, Monday, 7);
        Assert.Equal(["Dentist", "Holiday"], events.Select(item => item.Title).ToArray());
        var allDay = events.Single(item => item.Id == dayId);
        Assert.Equal(Monday.AddDays(2), allDay.DueDate);
        Assert.Equal(Monday.AddDays(3), allDay.EndDate);
        Assert.Null(allDay.StartUtc);
        var timed = await h.Calendar.Get(timedId, CancellationToken.None);
        Assert.Equal("Main St", timed.Location);
        Assert.Equal(Zone, timed.Zone);
        Assert.Equal("v1", timed.Etag);
        Assert.False(timed.Recurring);
    }

    [PlanningFact]
    public async Task CreateWithTheSameIdIsARetryAndAnotherUsersIdConflicts()
    {
        using var alice = new PlanningHarness(database.Source!);
        using var bob = new PlanningHarness(database.Source!);
        var draft = new CalendarCreateRequestDto(NewId(), "Retry", "", Zone, DueDate: Monday);
        var first = await alice.Calendar.Create(draft, CancellationToken.None);
        Assert.Equal(first, await alice.Calendar.Create(draft, CancellationToken.None));
        Assert.Single(await Week(alice, Monday, 7));
        await Assert.ThrowsAsync<ApiErrorException>(() => bob.Calendar.Create(draft, CancellationToken.None));
        Assert.Empty(await Week(bob, Monday, 7));
    }

    [PlanningFact]
    public async Task AWeeklySeriesKeepsItsLocalTimeAcrossTheDaylightSavingChange()
    {
        using var h = new PlanningHarness(database.Source!);
        await h.Calendar.Create(Weekly(), CancellationToken.None);

        var events = await Week(h, Monday, 28);
        Assert.Equal(4, events.Length);
        Assert.All(events, item => Assert.True(item.Recurring));
        var zone = TimeZoneInfo.FindSystemTimeZoneById(Zone);
        Assert.All(events, item =>
            Assert.Equal(9, TimeZoneInfo.ConvertTime(item.StartUtc!.Value, zone).Hour)
        );
        // Toronto moved its clocks on 2027-03-14, so the UTC hour changes between the first and second Monday.
        Assert.Equal(14, events[0].StartUtc!.Value.Hour);
        Assert.Equal(13, events[1].StartUtc!.Value.Hour);
        Assert.Equal(events[0].SeriesId, events[3].SeriesId);
        Assert.Matches(@"^[0-9a-f]{32}_\d{8}T\d{6}Z$", events[2].Id);
    }

    [PlanningFact]
    public async Task EditingOneOccurrenceLeavesTheRestOfTheSeriesAlone()
    {
        using var h = new PlanningHarness(database.Source!);
        await h.Calendar.Create(Weekly(), CancellationToken.None);
        var second = (await Week(h, Monday))[1];

        var update = new CalendarUpdateRequestDto(
            second.Etag,
            second.Id,
            "Standup (moved)",
            second.Description,
            Zone,
            StartUtc: second.StartUtc!.Value.AddHours(2),
            EndUtc: second.EndUtc!.Value.AddHours(2)
        );
        await h.Calendar.Update(second.Id, update, CancellationToken.None);

        var events = await Week(h, Monday);
        Assert.Equal(4, events.Length);
        Assert.Equal(
            ["Standup", "Standup (moved)", "Standup", "Standup"],
            events.Select(item => item.Title).ToArray()
        );
        var moved = events[1];
        Assert.Equal(second.Id, moved.Id);
        Assert.Equal(second.StartUtc.Value.AddHours(2), moved.StartUtc);
        Assert.Equal("v1", moved.Etag);
        Assert.StartsWith("s", events[0].Etag);
    }

    [PlanningFact]
    public async Task CancellingAndCompletingOccurrencesAreIndependent()
    {
        using var h = new PlanningHarness(database.Source!);
        await h.Calendar.Create(Weekly(), CancellationToken.None);
        var events = await Week(h, Monday);

        await h.Calendar.Delete(events[1].Id, events[1].Etag, CancellationToken.None);
        await h.Calendar.SetCompletion(events[2].Id, new(events[2].Etag, true), CancellationToken.None);

        var after = await Week(h, Monday);
        Assert.Equal(3, after.Length);
        Assert.DoesNotContain(after, item => item.Id == events[1].Id);
        Assert.True(after.Single(item => item.Id == events[2].Id).Completed);
        Assert.False(after[0].Completed);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Calendar.Get(events[1].Id, CancellationToken.None)
        );
    }

    [PlanningFact]
    public async Task ABatchDeleteIsOneOperationAndOneUndoBringsEveryEventBack()
    {
        using var h = new PlanningHarness(database.Source!);
        var history = h.Get<IRecordHistoryService>();
        var series = await h.Calendar.Create(Weekly(count: 4), CancellationToken.None);
        var single = await h.Calendar.Create(
            new(NewId(), "Dentist", "", Zone, DueDate: Monday),
            CancellationToken.None
        );
        var kept = await h.Calendar.Create(
            new(NewId(), "Holiday", "", Zone, DueDate: Monday.AddDays(2)),
            CancellationToken.None
        );
        var before = await Week(h, Monday);
        var standups = before.Where(item => item.SeriesId == series).ToArray();
        Assert.Equal(4, standups.Length);
        h.Clock.Advance(TimeSpan.FromMinutes(1));

        // Two occurrences go on their own first, and then the rest of the series with them.
        var occurrences = await h.Calendar.DeleteBatch(
            [
                new(standups[0].Id, standups[0].Etag),
                new(standups[1].Id, standups[1].Etag),
                new(standups[1].Id, standups[1].Etag),
                new(kept, "v9"),
            ],
            CancellationToken.None
        );
        Assert.Equal([true, true, true, false], occurrences.Select(result => result.Ok));
        Assert.Equal("ETAG_CONFLICT", occurrences[3].Error!.Code);
        Assert.Equal(2, (await Week(h, Monday)).Count(item => item.SeriesId == series));

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await history.Undo(null, null, null, CancellationToken.None);
        Assert.Equal(before.Select(item => item.Id), (await Week(h, Monday)).Select(item => item.Id));

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        var whole = await h.Calendar.Get(series, CancellationToken.None);
        var all = await h.Calendar.DeleteBatch(
            [
                new(standups[2].Id, standups[2].Etag),
                new(series, whole.Etag),
                new(standups[3].Id, standups[3].Etag),
                new(single, "v1"),
            ],
            CancellationToken.None
        );
        Assert.All(all, result => Assert.True(result.Ok, result.Error?.Message));
        Assert.Equal([kept], (await Week(h, Monday)).Select(item => item.Id));

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await history.Undo(null, null, null, CancellationToken.None);
        Assert.Equal(before.Select(item => item.Id), (await Week(h, Monday)).Select(item => item.Id));
    }

    [PlanningFact]
    public async Task StaleEtagsAndSeriesIdsAreRejectedWhereTheyShouldBe()
    {
        using var h = new PlanningHarness(database.Source!);
        var seriesId = await h.Calendar.Create(Weekly(), CancellationToken.None);
        var events = await Week(h, Monday);

        var stale = await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Calendar.Delete(events[0].Id, "s999", CancellationToken.None)
        );
        Assert.Equal(409, stale.Status);
        // A series cannot be completed as a whole.
        var master = await h.Calendar.Get(seriesId, CancellationToken.None);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Calendar.SetCompletion(seriesId, new(master.Etag, true), CancellationToken.None)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            h.Calendar.Get(
                seriesId.Replace(seriesId[..4], "ffff") + "_20270301T140000Z",
                CancellationToken.None
            )
        );
    }

    [PlanningFact]
    public async Task PatchingTheSeriesChangesEveryOccurrenceAndDropsExceptions()
    {
        using var h = new PlanningHarness(database.Source!);
        var seriesId = await h.Calendar.Create(Weekly(), CancellationToken.None);
        var events = await Week(h, Monday);
        await h.Calendar.Delete(events[1].Id, events[1].Etag, CancellationToken.None);
        var master = await h.Calendar.Get(seriesId, CancellationToken.None);

        var patch = new EventPatchDto
        {
            Etag = master.Etag,
            Scope = "series",
            Title = "Team sync",
            Recurrence = "daily",
            RecurrenceCount = 3,
        };
        await h.Get<DayByDay.Planning.Business.TaskItem.Abstractions.IEventPatchService>()
            .Patch(seriesId, patch, CancellationToken.None);

        var after = await Week(h, Monday, 14);
        Assert.Equal(3, after.Length);
        Assert.All(after, item => Assert.Equal("Team sync", item.Title));
        Assert.Equal(
            Monday.AddDays(1),
            DateOnly.FromDateTime(
                TimeZoneInfo
                    .ConvertTime(after[1].StartUtc!.Value, TimeZoneInfo.FindSystemTimeZoneById(Zone))
                    .DateTime
            )
        );
    }

    [PlanningFact]
    public async Task PatchSetsAttendeesAndAMeetingLinkAndClearsWithNull()
    {
        using var h = new PlanningHarness(database.Source!);
        var id = await h.Calendar.Create(
            new(NewId(), "Review", "Agenda", Zone, DueDate: Monday),
            CancellationToken.None
        );
        var service = h.Get<DayByDay.Planning.Business.TaskItem.Abstractions.IEventPatchService>();
        var first = await h.Calendar.Get(id, CancellationToken.None);

        await service.Patch(
            id,
            new EventPatchDto
            {
                Etag = first.Etag,
                DescriptionAppend = "Item two",
                MeetingLink = "https://meet.example.test/room",
                Attendees = [new("Guest@Example.test", "Guest")],
            },
            CancellationToken.None
        );
        var saved = await h.Calendar.Get(id, CancellationToken.None);
        Assert.Equal("Agenda\nItem two", saved.Description);
        Assert.Equal("https://meet.example.test/room", saved.MeetingLink);
        Assert.Equal("guest@example.test", Assert.Single(saved.Attendees!).Email);
        Assert.Equal(1, saved.AttendeeCount);

        await service.Patch(
            id,
            new EventPatchDto
            {
                Etag = saved.Etag,
                MeetingLink = null,
                Attendees = null,
            },
            CancellationToken.None
        );
        var cleared = await h.Calendar.Get(id, CancellationToken.None);
        Assert.Null(cleared.MeetingLink);
        Assert.Empty(cleared.Attendees!);
        Assert.Equal("Agenda\nItem two", cleared.Description);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Patch(
                id,
                new EventPatchDto { Etag = cleared.Etag, MeetingLink = "http://insecure.example.test" },
                CancellationToken.None
            )
        );
    }

    [PlanningFact]
    public async Task SearchAndChangesAreServedFromTheDatabaseForOneUser()
    {
        using var alice = new PlanningHarness(database.Source!);
        using var bob = new PlanningHarness(database.Source!);
        await alice.Calendar.Create(
            new(NewId(), "Reunião semanal", "", Zone, DueDate: Monday),
            CancellationToken.None
        );
        await alice.Calendar.Create(new(NewId(), "Gym", "", Zone, DueDate: Monday), CancellationToken.None);
        await bob.Calendar.Create(
            new(NewId(), "Reunião privada", "", Zone, DueDate: Monday),
            CancellationToken.None
        );

        var page = await alice.Calendar.Search(
            new(Monday, Monday.AddDays(7), Zone, "reuniao"),
            CancellationToken.None
        );
        Assert.Equal("Reunião semanal", Assert.Single(page.Events).Title);
        Assert.Equal(1, page.Total);
        var changes = await alice.Calendar.Changes(
            DateTimeOffset.MinValue.AddYears(1),
            CancellationToken.None
        );
        Assert.Equal(2, changes.Changes.Length);
        Assert.DoesNotContain(changes.Changes, item => item.Title.Contains("privada"));
    }

    [PlanningFact]
    public async Task DescriptionsBeyondTheGoogleLimitAreKept()
    {
        using var h = new PlanningHarness(database.Source!);
        var id = await h.Calendar.Create(
            new(NewId(), "Long notes", new string('n', 12_000), Zone, DueDate: Monday),
            CancellationToken.None
        );
        Assert.Equal(12_000, (await h.Calendar.Get(id, CancellationToken.None)).Description.Length);
    }
}
