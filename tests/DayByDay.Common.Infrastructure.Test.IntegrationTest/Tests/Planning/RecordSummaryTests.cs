using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Constants;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// The titles and times that another feature shows for the IDs it kept, such as the links of a text conversation.
[Collection("planning")]
public sealed class RecordSummaryTests(PlanningDatabase database)
{
    private const string Zone = "America/Toronto";
    private static readonly DateOnly Day = new(2027, 1, 4);
    private static readonly DateTimeOffset Nine = new(2027, 1, 4, 14, 0, 0, TimeSpan.Zero);

    private static Task<RecordSummaryDto[]> Find(
        PlanningHarness h,
        string[]? tasks = null,
        string[]? events = null
    ) => h.Get<IRecordsService>().Find(tasks ?? [], events ?? [], default);

    private static Task<string> Event(PlanningHarness h, string title, string recurrence = "none") =>
        h.Calendar.Create(
            new(
                Guid.NewGuid().ToString("N"),
                title,
                "",
                Zone,
                StartUtc: Nine,
                EndUtc: Nine.AddHours(1),
                Recurrence: recurrence
            ),
            default
        );

    private static async Task<CalendarEventDto[]> Weeks(PlanningHarness h, string series) =>
        [
            .. (await h.Calendar.List(Day, Day.AddDays(28), Zone, default)).Events.Where(item =>
                item.SeriesId == series
            ),
        ];

    [PlanningFact]
    public async Task TasksAndEventsAreReadTogetherWithTheirPresentTitlesAndTimes()
    {
        using var h = new PlanningHarness(database.Source!);
        using var neighbour = new PlanningHarness(database.Source!);
        var task = await h.Tasks.Create(new("@default", "Buy cheese", "", Day, false), default);
        var gone = await h.Tasks.Create(new("@default", "Forgotten", "", null, false), default);
        var visit = await Event(h, "Dentist");
        var holiday = await h.Calendar.Create(
            new(Guid.NewGuid().ToString("N"), "Holiday", "", Zone, DueDate: Day.AddDays(2)),
            default
        );
        var other = await Event(neighbour, "Private");
        var removed = await h.Tasks.Find(gone, default);
        await h.Tasks.Delete(gone, removed.ListId, removed.Etag, default);

        var found = await Find(h, [task, gone, task, "nonsense"], [holiday, visit, other, "nonsense", ""]);
        Assert.Equal<RecordSummaryDto>(
            [
                new("event", visit, "Dentist", Nine, Nine.AddHours(1), null),
                new("event", holiday, "Holiday", null, null, Day.AddDays(2)),
                new("task", task, "Buy cheese", null, null, Day),
            ],
            [.. found.OrderBy(row => row.Kind).ThenBy(row => row.Title)]
        );
        Assert.Empty(await Find(h));
        Assert.Empty(await Find(neighbour, [task], [visit]));

        var ids = Enumerable.Range(0, PlanningLimits.MaxRecords).Select(_ => Guid.NewGuid().ToString("D"));
        Assert.Empty(await Find(h, [.. ids]));
        var many = await Assert.ThrowsAsync<ApiErrorException>(() => Find(h, [.. ids], [visit]));
        Assert.Equal(("invalid_batch", 422), (many.Message, many.Status));
    }

    // An occurrence is found by its own ID for as long as the calendar shows it, also after it moved.
    [PlanningFact]
    public async Task ARepeatingEventIsFoundByTheDatesThatItStillHas()
    {
        using var h = new PlanningHarness(database.Source!);
        var series = await Event(h, "Class", "weekly");
        var dates = await Weeks(h, series);
        Assert.Equal(4, dates.Length);
        await h.Calendar.Delete(dates[1].Id, dates[1].Etag, default);
        await h.Calendar.Update(
            dates[2].Id,
            new(
                dates[2].Etag,
                dates[2].Id,
                "Class (moved)",
                "",
                Zone,
                StartUtc: dates[2].StartUtc!.Value.AddHours(3),
                EndUtc: dates[2].EndUtc!.Value.AddHours(3)
            ),
            default
        );
        // The same time of day on a date that the series never has.
        var never = dates[0].Id.Replace("20270104", "20270105", StringComparison.Ordinal);
        Assert.NotEqual(dates[0].Id, never);

        var found = await Find(h, events: [series, .. dates.Select(item => item.Id), never]);
        Assert.Equal(
            [
                (series, "Class", Nine),
                (dates[0].Id, "Class", Nine),
                (dates[2].Id, "Class (moved)", Nine.AddDays(14).AddHours(3)),
                (dates[3].Id, "Class", Nine.AddDays(21)),
            ],
            found
                .OrderBy(row => row.Id == series ? 0 : 1)
                .ThenBy(row => row.StartUtc)
                .Select(row => (row.Id, row.Title, row.StartUtc!.Value))
        );
        // Each of them says the same as the calendar does.
        foreach (var row in found)
        {
            var item = await h.Calendar.Get(row.Id, default);
            Assert.Equal((item.Title, item.StartUtc, item.EndUtc), (row.Title, row.StartUtc, row.EndUtc));
        }

        // A task whose ID looks like an event is not an event, and the end of the series ends its dates.
        Assert.Empty(await Find(h, tasks: [series]));
        var whole = await h.Calendar.Get(series, default);
        await h.Calendar.Delete(series, whole.Etag, default);
        Assert.Empty(await Find(h, events: [series, .. dates.Select(item => item.Id)]));
    }
}
