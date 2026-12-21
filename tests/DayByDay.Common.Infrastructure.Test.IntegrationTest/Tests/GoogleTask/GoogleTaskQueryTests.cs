using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Planning.Business.TaskItem.Service;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;

public sealed class GoogleTaskQueryTests
{
    private sealed class Credentials : IGoogleCalendarCredentials
    {
        public ValueTask<string?> GetAccessToken(CancellationToken ct) =>
            ValueTask.FromResult<string?>("fixture");
    }

    // Answers each Google route from fixed lists, so a test does not depend on call order.
    private sealed class Transport(
        Dictionary<string, object[]> tasks,
        object[]? events = null,
        bool badRequestForUnknown = false
    ) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/tasks/v1/users/@me/lists")
            {
                return Reply(new { items = tasks.Keys.Select(id => new { id, title = id }) });
            }
            if (path.StartsWith("/calendar/v3/calendars/primary/events", StringComparison.Ordinal))
            {
                return Reply(new { accessRole = "owner", items = events ?? [] });
            }
            var parts = path.Split('/');
            if (parts is [_, _, _, "lists", var list, "tasks"] && tasks.TryGetValue(list, out var rows))
            {
                return Reply(new { items = rows });
            }
            if (
                parts is [_, _, _, "lists", var owner, "tasks", var id]
                && tasks.TryGetValue(owner, out var all)
            )
            {
                var found = all.FirstOrDefault(row =>
                    JsonSerializer.SerializeToElement(row).GetProperty("id").GetString() == id
                );
                return found == null
                    ? Task.FromResult(
                        new HttpResponseMessage(
                            badRequestForUnknown ? HttpStatusCode.BadRequest : HttpStatusCode.NotFound
                        )
                    )
                    : Reply(found);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static Task<HttpResponseMessage> Reply(object body) =>
            Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) }
            );
    }

    private static object Row(
        string id,
        string title,
        string notes = "",
        string status = "needsAction",
        string? due = null,
        (int Year, int Month, int Day)? deadline = null
    ) =>
        new
        {
            id,
            etag = "v-" + id,
            title,
            notes,
            status,
            due,
            deadline = deadline is { } d
                ? new
                {
                    date = new
                    {
                        year = d.Year,
                        month = d.Month,
                        day = d.Day,
                    },
                }
                : null,
        };

    private static ServiceProvider Services(Transport http) =>
        new ServiceCollection()
            .AddTaskItemBusiness()
            .AddSingleton<IGoogleCalendarCredentials>(new Credentials())
            .AddSingleton<IChangeLog>(new PlanningChangeLog())
            .AddSingleton<IHttpClientFactory>(http)
            .BuildServiceProvider();

    private static Transport Fixture(bool badRequestForUnknown = false) =>
        new(
            new()
            {
                ["personal"] =
                [
                    Row("t1", "Renovar passaporte", "Levar a fotografia", due: "2026-12-18T00:00:00.000Z"),
                    Row("t2", "Pay the invoice", "Utilities", "completed", "2026-12-20T00:00:00.000Z"),
                    Row(
                        "t3",
                        "Plan the trip",
                        new string('x', 500),
                        due: "2026-12-24T00:00:00.000Z",
                        deadline: (2026, 12, 30)
                    ),
                ],
                ["work"] =
                [
                    Row("t4", "Review RECIÉN llegados", "Reunião com o time", deadline: (2026, 12, 19)),
                ],
            },
            badRequestForUnknown: badRequestForUnknown
        );

    [Fact]
    public async Task ACallWithoutFiltersReturnsExactlyWhatTheFullListReturns()
    {
        await using var services = Services(Fixture());
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var all = await tasks.List(default);
        var page = await tasks.Search(new(), default);
        Assert.False(page.HasMore);
        Assert.Equal(JsonSerializer.Serialize(all.Tasks), JsonSerializer.Serialize(page.Tasks));
        Assert.Equal(JsonSerializer.Serialize(all.Lists), JsonSerializer.Serialize(page.Lists));
    }

    [Fact]
    public async Task StatusAndDateFiltersCombineAndReturnOnlyTheMatchingSubset()
    {
        await using var services = Services(Fixture());
        var tasks = services.GetRequiredService<GoogleTasksService>();

        async Task<string[]> Ids(GoogleTaskQueryDto filter) =>
            (await tasks.Search(filter, default))
                .Tasks.Cast<GoogleTaskDto>()
                .Select(task => task.Id)
                .ToArray();

        Assert.Equal(["t1", "t3", "t4"], await Ids(new(Status: "open")));
        Assert.Equal(["t2"], await Ids(new(Status: "completed")));
        Assert.Equal(["t1", "t2", "t3", "t4"], await Ids(new(Status: "all")));
        Assert.Equal(
            ["t1"],
            await Ids(new(Status: "open", DueFrom: new(2026, 12, 1), DueTo: new(2026, 12, 19)))
        );
        Assert.Equal(["t2", "t3"], await Ids(new(DueFrom: new(2026, 12, 19))));
        Assert.Equal(["t3", "t4"], await Ids(new(DeadlineFrom: new(2026, 12, 19))));
        Assert.Equal(["t4"], await Ids(new(DeadlineTo: new(2026, 12, 19))));
        Assert.Equal(["t4"], await Ids(new(ListId: "work")));
        // Tasks without the date never satisfy a bound on it.
        Assert.Empty(await Ids(new(Status: "completed", DeadlineFrom: new(2026, 1, 1))));
    }

    [Theory]
    [InlineData("REUNIAO", "t4")]
    [InlineData("reunião", "t4")]
    [InlineData("fotografia", "t1")]
    [InlineData("recien", "t4")]
    [InlineData("INVOICE", "t2")]
    public async Task SearchIgnoresCaseAndAccentsInTitleAndDescription(string term, string id)
    {
        await using var services = Services(Fixture());
        var page = await services.GetRequiredService<GoogleTasksService>().Search(new(Search: term), default);
        Assert.Equal([id], page.Tasks.Cast<GoogleTaskDto>().Select(task => task.Id));
    }

    [Fact]
    public async Task SummaryOmitsTheDescriptionAndKeepsAnExcerptOfAtMost200Characters()
    {
        await using var services = Services(Fixture());
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var page = await tasks.Search(new(Fields: "summary", ListId: "personal"), default);
        var summaries = page.Tasks.Cast<GoogleTaskSummaryDto>().ToArray();
        Assert.Equal(3, summaries.Length);
        Assert.Equal(200, summaries[2].DescriptionExcerpt.Length);
        Assert.Equal("Levar a fotografia", summaries[0].DescriptionExcerpt);
        var json = JsonSerializer.Serialize(
            page.Tasks,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
        );
        Assert.DoesNotContain("\"description\"", json);
        Assert.DoesNotContain(new string('x', 201), json);
        Assert.Equal(
            [
                "completed",
                "deadline",
                "descriptionExcerpt",
                "dueDate",
                "etag",
                "id",
                "itemsChecked",
                "itemsTotal",
                "listId",
                "priority",
                "syncState",
                "title",
            ],
            JsonSerializer
                .SerializeToElement(summaries[0], new JsonSerializerOptions(JsonSerializerDefaults.Web))
                .EnumerateObject()
                .Select(property => property.Name)
                .Order()
        );
        var full = await tasks.Search(new(Fields: "full"), default);
        Assert.All(full.Tasks, task => Assert.IsType<GoogleTaskDto>(task));
    }

    [Fact]
    public async Task PagesReportWhetherMoreTasksRemain()
    {
        await using var services = Services(Fixture());
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var first = await tasks.Search(new(Limit: 3), default);
        Assert.Equal(3, first.Tasks.Length);
        Assert.True(first.HasMore);
        var second = await tasks.Search(new(Offset: 3, Limit: 3), default);
        Assert.Single(second.Tasks);
        Assert.False(second.HasMore);
    }

    [Theory]
    [InlineData("status", "done")]
    [InlineData("fields", "tiny")]
    public async Task InvalidFiltersAreRejectedWithTheFieldName(string field, string value)
    {
        await using var services = Services(Fixture());
        var filter =
            field == "status" ? new GoogleTaskQueryDto(Status: value) : new GoogleTaskQueryDto(Fields: value);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            services.GetRequiredService<GoogleTasksService>().Search(filter, default)
        );
        Assert.Equal("invalid_filter", error.Message);
        Assert.Equal(field, error.Details!["field"]);
    }

    [Fact]
    public async Task ReversedRangesLongSearchesAndBadPagesAreRejected()
    {
        await using var services = Services(Fixture());
        var tasks = services.GetRequiredService<GoogleTasksService>();
        foreach (
            var filter in new[]
            {
                new GoogleTaskQueryDto(DueFrom: new(2026, 12, 2), DueTo: new(2026, 12, 1)),
                new GoogleTaskQueryDto(DeadlineFrom: new(2026, 12, 2), DeadlineTo: new(2026, 12, 1)),
                new GoogleTaskQueryDto(Search: new string('a', 101)),
            }
        )
        {
            Assert.Equal(
                "invalid_filter",
                (await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Search(filter, default))).Message
            );
        }
        Assert.Equal(
            "invalid_page",
            (
                await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Search(new(Limit: 101), default))
            ).Message
        );
    }

    [Fact]
    public async Task FindReturnsTheCompleteTaskFromWhicheverListHoldsIt()
    {
        await using var services = Services(Fixture());
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var task = await tasks.Find("t4", default);
        Assert.Equal("work", task.ListId);
        Assert.Equal("Reunião com o time", task.Description);
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Find("nope", default));
        Assert.Equal(404, missing.Status);
        Assert.Equal("google_task_missing", missing.Message);
        // An ID that cannot belong to Google names no task.
        foreach (var impossible in new[] { "mcp/1", "not a task", "a\"b" })
        {
            var unknown = await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Find(impossible, default));
            Assert.Equal(("google_task_missing", 404), (unknown.Message, unknown.Status));
        }
    }

    [Fact]
    public async Task FindTreatsAGoogleBadRequestForAnUnknownIdAsMissing()
    {
        await using var services = Services(Fixture(badRequestForUnknown: true));
        var tasks = services.GetRequiredService<GoogleTasksService>();
        Assert.Equal("work", (await tasks.Find("t4", default)).ListId);
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Find("AbCdEf123", default));
        Assert.Equal(("google_task_missing", 404), (missing.Message, missing.Status));
    }

    [Fact]
    public async Task EventSearchMatchesTitleDescriptionAndLocationWithoutAccents()
    {
        object Event(string id, string title, string description, string location) =>
            new
            {
                id,
                etag = "\"v1\"",
                status = "confirmed",
                summary = title,
                description,
                location,
                start = new { date = "2026-12-21" },
                end = new { date = "2026-12-22" },
            };
        var http = new Transport(
            [],
            [
                Event("e1", "Dentista", "Limpeza", "Clínica Sol"),
                Event("e2", "Almoço", "Com a Joana", ""),
                Event("e3", "Lunch", "Café", "Praça"),
            ]
        );
        await using var services = Services(http);
        var calendar = services.GetRequiredService<CalendarService>();

        async Task<string[]> Ids(string? search, int limit = 50, int offset = 0) =>
            (
                await calendar.Search(
                    new(new(2026, 12, 21), new(2026, 12, 22), "America/Vancouver", search, offset, limit),
                    default
                )
            )
                .Events.Select(item => item.Id)
                .ToArray();

        Assert.Equal(["e1", "e2", "e3"], await Ids(null));
        Assert.Equal(["e1"], await Ids("clinica"));
        Assert.Equal(["e2"], await Ids("ALMOCO"));
        Assert.Equal(["e3"], await Ids("cafe"));
        Assert.Equal(["e2"], await Ids("joana"));
        Assert.Empty(await Ids("missing"));
        var paged = await calendar.Search(
            new(new(2026, 12, 21), new(2026, 12, 22), "America/Vancouver", null, 0, 2),
            default
        );
        Assert.True(paged.HasMore);
        var plain = await calendar.List(new(2026, 12, 21), new(2026, 12, 22), "America/Vancouver", default);
        Assert.Equal(plain.Events.Select(item => item.Id), (await Ids(null)));
    }
}
