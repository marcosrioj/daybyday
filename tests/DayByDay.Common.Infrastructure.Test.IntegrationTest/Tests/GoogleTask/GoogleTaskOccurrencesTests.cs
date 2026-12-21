using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Planning.Business.TaskItem.Service;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;

public sealed class GoogleTaskOccurrencesTests
{
    private static readonly DateOnly From = new(2026, 12, 18);
    private static readonly DateOnly To = new(2027, 1, 2);

    private sealed class Credentials(string? token) : IGoogleOccurrenceCredentials
    {
        public ValueTask<string?> GetAccessToken(CancellationToken ct) => ValueTask.FromResult(token);
    }

    private sealed class Transport(Func<int, JsonElement, HttpResponseMessage> reply)
        : HttpMessageHandler,
            IHttpClientFactory
    {
        public int Calls { get; private set; }

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://tasksmcp.googleapis.com/mcp/v1self", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer fixture", request.Headers.Authorization!.ToString());
            Assert.Equal("application/json, text/event-stream", request.Headers.Accept.ToString());
            Assert.Equal("2026-07-28", Assert.Single(request.Headers.GetValues("MCP-Protocol-Version")));
            Assert.Equal("tools/call", Assert.Single(request.Headers.GetValues("Mcp-Method")));
            Assert.Equal("list_tasks", Assert.Single(request.Headers.GetValues("Mcp-Name")));
            var message = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Equal("2.0", message.GetProperty("jsonrpc").GetString());
            Assert.Equal(++Calls, message.GetProperty("id").GetInt32());
            Assert.Equal("tools/call", message.GetProperty("method").GetString());
            var parameters = message.GetProperty("params");
            Assert.Equal("list_tasks", parameters.GetProperty("name").GetString());
            Assert.False(parameters.TryGetProperty("inputResponses", out _));
            return reply(Calls, parameters.GetProperty("arguments"));
        }
    }

    private static ServiceProvider Services(Transport transport, string? token = "fixture") =>
        new ServiceCollection()
            .AddTaskItemBusiness()
            .AddSingleton<IGoogleOccurrenceCredentials>(new Credentials(token))
            .AddSingleton<IHttpClientFactory>(transport)
            .BuildServiceProvider();

    private static HttpResponseMessage Success(int id, object page) =>
        new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(
                new
                {
                    jsonrpc = "2.0",
                    id,
                    result = new { structuredContent = page },
                }
            ),
        };

    [Fact]
    public async Task ListsOnlyReturnedDatesAcrossPagesWithoutExpandingRules()
    {
        using var http = new Transport(
            (id, arguments) =>
            {
                Assert.Equal(100, arguments.GetProperty("pageSize").GetInt32());
                var filter = arguments.GetProperty("filter");
                Assert.False(filter.TryGetProperty("taskListId", out _));
                Assert.False(filter.GetProperty("includeDeleted").GetBoolean());
                Assert.Equal("ALL", filter.GetProperty("state").GetString());
                var window = filter.GetProperty("timeFilter");
                Assert.Equal("SCHEDULED_TIME", window.GetProperty("property").GetString());
                Assert.Equal("2026-12-18", window.GetProperty("startDate").GetString());
                Assert.Equal("2027-01-01", window.GetProperty("endDate").GetString());
                if (id == 1)
                {
                    Assert.False(arguments.TryGetProperty("pageToken", out _));
                    return Success(
                        id,
                        new
                        {
                            tasks = new object[]
                            {
                                new
                                {
                                    id = "dues",
                                    title = "Pay club dues",
                                    scheduledDate = "2027-01-01",
                                    lastModified = "2026-12-18T16:00:00-08:00",
                                    link = "https://tasks.google.com/task/dues?authuser=0",
                                    recurrenceRule = new
                                    {
                                        weeklySchedule = new { daysOfWeek = new[] { "MONDAY", "FRIDAY" } },
                                        interval = 2,
                                        countLimit = 6,
                                    },
                                },
                                new { id = "early", scheduledDate = "2026-12-17" },
                                new { id = "late", scheduledDate = "2027-01-02" },
                                new
                                {
                                    id = "deleted",
                                    scheduledDate = "2026-12-18",
                                    deleted = true,
                                },
                                new { id = "undated", deadlineDate = "2026-12-19" },
                            },
                            nextPageToken = "opaque +/&=",
                        }
                    );
                }
                Assert.Equal("opaque +/&=", arguments.GetProperty("pageToken").GetString());
                const string page = """
                    {"tasks":[{"id":"books","scheduledDate":"2026-12-18","completed":true,"link":"https://tasks.google.com.example.org/task"}]}
                    """;
                var data = JsonSerializer.Serialize(
                    new
                    {
                        jsonrpc = "2.0",
                        id,
                        result = new { content = new[] { new { type = "text", text = page } } },
                    }
                );
                var stream =
                    ": ping\n\ndata: {\"jsonrpc\":\"2.0\",\"method\":\"notifications/progress\"}\n\n"
                    + $"event: message\ndata: {data}\n\n";
                return new(HttpStatusCode.OK)
                {
                    Content = new StringContent(stream, Encoding.UTF8, "text/event-stream"),
                };
            }
        );
        await using var services = Services(http);
        var response = await services.GetRequiredService<GoogleTasksService>().Occurrences(From, To, default);
        Assert.True(response.Connected);
        Assert.Equal(2, http.Calls);
        Assert.Equal(["mcp/books", "mcp/dues"], response.Occurrences.Select(x => x.Id));
        Assert.All(response.Occurrences, row => Assert.True(row.ReadOnly));
        var first = response.Occurrences[0];
        Assert.Equal(From, first.ScheduledDate);
        Assert.True(first.Completed);
        Assert.Null(first.Recurrence);
        Assert.Null(first.WebLink);
        var last = response.Occurrences[1];
        Assert.Equal("Pay club dues", last.Title);
        Assert.True(last.CountLimited);
        Assert.Equal(new DateOnly(2027, 1, 11), last.NextDate);
        Assert.False(last.Completed);
        Assert.Equal("Every 2 weeks on Monday, Friday · 6 occurrences", last.Recurrence);
        Assert.Equal("https://tasks.google.com/task/dues", last.WebLink);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 0, 0, 0, TimeSpan.Zero), last.UpdatedUtc);
        Assert.Equal(TimeSpan.Zero, last.UpdatedUtc!.Value.Offset);
    }

    [Theory]
    [InlineData("""{"dailySchedule":{},"interval":3}""", "Every 3 days")]
    [InlineData("""{"monthlySchedule":{"dayOfMonth":18}}""", "Every month on day 18")]
    [InlineData("""{"monthlySchedule":{"dayOfMonth":-1}}""", "Every month on the last day")]
    [InlineData(
        """{"monthlySchedule":{"monthlyDayOfWeek":{"weekNumber":-1,"dayOfWeek":"FRIDAY"}}}""",
        "Every month on the last Friday"
    )]
    [InlineData(
        """{"yearlySchedule":{},"endDate":"2028-12-18"}""",
        "Every year on December 18 until 2028-12-18"
    )]
    public async Task DescribesTheReturnedRuleForASingleDay(string rule, string summary)
    {
        using var http = new Transport(
            (id, arguments) =>
            {
                var window = arguments.GetProperty("filter").GetProperty("timeFilter");
                Assert.Equal(
                    window.GetProperty("startDate").GetString(),
                    window.GetProperty("endDate").GetString()
                );
                return Success(
                    id,
                    new
                    {
                        tasks = new[]
                        {
                            new
                            {
                                id = "item",
                                scheduledDate = From,
                                recurrenceRule = JsonElement.Parse(rule),
                            },
                        },
                    }
                );
            }
        );
        await using var services = Services(http);
        var response = await services
            .GetRequiredService<GoogleTasksService>()
            .Occurrences(From, From.AddDays(1), default);
        Assert.Equal(summary, Assert.Single(response.Occurrences).Recurrence);
    }

    [Theory]
    [InlineData("2026-12-31", """{"dailySchedule":{}}""", "2027-01-01")]
    [InlineData("2026-12-18", """{"dailySchedule":{},"interval":3,"endDate":"2026-12-21"}""", "2026-12-21")]
    [InlineData("2026-12-18", """{"dailySchedule":{},"interval":3,"endDate":"2026-12-20"}""", null)]
    [InlineData("2026-12-18", """{"dailySchedule":{},"countLimit":6}""", "2026-12-19")]
    [InlineData("2026-12-18", """{"dailySchedule":{},"countLimit":1}""", null)]
    [InlineData("2026-12-18", """{"dailySchedule":{},"countLimit":2,"endDate":"2026-12-20"}""", null)]
    [InlineData("2026-12-18", """{"dailySchedule":{},"interval":0}""", null)]
    [InlineData("2026-12-18", """{"dailySchedule":{},"yearlySchedule":{}}""", null)]
    [InlineData("2026-12-18", """{"weeklySchedule":{"daysOfWeek":["MONDAY"]}}""", null)]
    [InlineData("2026-12-18", """{"weeklySchedule":{"daysOfWeek":["FRIDAY","FRIDAY"]}}""", null)]
    [InlineData(
        "2026-12-21",
        """{"weeklySchedule":{"daysOfWeek":["THURSDAY","MONDAY"]},"interval":2}""",
        "2026-12-24"
    )]
    [InlineData(
        "2026-12-24",
        """{"weeklySchedule":{"daysOfWeek":["THURSDAY","MONDAY"]},"interval":2}""",
        "2027-01-04"
    )]
    [InlineData("2026-12-20", """{"weeklySchedule":{"daysOfWeek":["MONDAY","SUNDAY"]}}""", "2026-12-21")]
    [InlineData("2027-01-31", """{"monthlySchedule":{"dayOfMonth":31}}""", "2027-03-31")]
    [InlineData("2028-01-31", """{"monthlySchedule":{"dayOfMonth":-1}}""", "2028-02-29")]
    [InlineData("2028-01-30", """{"monthlySchedule":{"dayOfMonth":-1}}""", null)]
    [InlineData(
        "2027-01-22",
        """{"monthlySchedule":{"monthlyDayOfWeek":{"weekNumber":4,"dayOfWeek":"FRIDAY"}},"interval":2}""",
        "2027-03-26"
    )]
    [InlineData(
        "2027-01-29",
        """{"monthlySchedule":{"monthlyDayOfWeek":{"weekNumber":-1,"dayOfWeek":"FRIDAY"}}}""",
        "2027-02-26"
    )]
    [InlineData("2028-02-29", """{"yearlySchedule":{}}""", "2032-02-29")]
    [InlineData("2026-12-18", """{"yearlySchedule":{},"interval":2}""", "2028-12-18")]
    [InlineData("9999-12-30", """{"dailySchedule":{},"interval":2}""", null)]
    [InlineData("2026-12-18", """{"yearlySchedule":{},"interval":2147483647}""", null)]
    public async Task ProjectsACandidateDateWithoutAddingAnOccurrence(
        string date,
        string rule,
        string? expected
    )
    {
        var current = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var http = new Transport(
            (id, _) =>
                Success(
                    id,
                    new
                    {
                        tasks = new[]
                        {
                            new
                            {
                                id = "fixture",
                                link = "https://tasks.google.com/task/fixture",
                                title = "Check supplies",
                                scheduledDate = current,
                                recurrenceRule = JsonElement.Parse(rule),
                            },
                        },
                    }
                )
        );
        await using var services = Services(http);
        var response = await services
            .GetRequiredService<GoogleTasksService>()
            .Occurrences(current, current.AddDays(1), default);
        var occurrence = Assert.Single(response.Occurrences);
        Assert.Equal(expected, occurrence.NextDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task InvalidRangeDisconnectionAndCancellationAvoidTheProvider()
    {
        using var http = new Transport((_, _) => throw new InvalidOperationException());
        await using var services = Services(http, null);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        foreach (var end in new[] { From.AddDays(-1), From, From.AddDays(63) })
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                tasks.Occurrences(From, end, default)
            );
            Assert.Equal("invalid_calendar_range", error.Message);
        }
        var page = await tasks.Occurrences(From, From.AddDays(62), default);
        Assert.False(page.Connected);
        Assert.Empty(page.Occurrences);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            tasks.Occurrences(From, To, new CancellationToken(true))
        );
        Assert.Equal(0, http.Calls);
    }

    [Theory]
    [InlineData(401, "google_reconnect")]
    [InlineData(403, "google_task_occurrences_denied")]
    [InlineData(503, "google_task_occurrences_unavailable")]
    public async Task ProviderFailuresStayPrivate(int status, string code)
    {
        using var http = new Transport(
            (_, _) =>
                new HttpResponseMessage((HttpStatusCode)status)
                {
                    Content = new StringContent("Private diagnostic"),
                }
        );
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Occurrences(From, To, default));
        Assert.Equal(code, error.Message);
        Assert.Equal(1, http.Calls);
    }

    [Theory]
    [InlineData(
        """{"jsonrpc":"2.0","id":1,"result":{"resultType":"input_required"}}""",
        "google_task_occurrences_denied"
    )]
    [InlineData("""{"jsonrpc":"2.0","id":1,"error":{"code":-32021}}""", "google_task_occurrences_denied")]
    [InlineData(
        """{"jsonrpc":"2.0","id":1,"result":{"isError":true,"content":[{"type":"text","text":"Private"}]}}"""
    )]
    [InlineData("""{"jsonrpc":"2.0","id":2,"result":{"structuredContent":{"tasks":[]}}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":1,"result":{"structuredContent":{"tasks":[null]}}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":1,"result":{"structuredContent":{"error":"Private"}}}""")]
    [InlineData("Private diagnostic")]
    public async Task RefusesInvalidRepliesAndApprovalRequests(
        string body,
        string code = "google_task_occurrences_unavailable"
    )
    {
        using var http = new Transport(
            (_, _) =>
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                }
        );
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Occurrences(From, To, default));
        Assert.Equal(code, error.Message);
        Assert.Equal(1, http.Calls);
    }

    [Theory]
    [InlineData(true, 2, "google_task_occurrences_unavailable")]
    [InlineData(false, 50, "google_tasks_limit")]
    public async Task NeverReturnsPartialPages(bool repeatToken, int calls, string code)
    {
        using var http = new Transport(
            (id, _) =>
                Success(
                    id,
                    new
                    {
                        tasks = new[] { new { id = "one", scheduledDate = From } },
                        nextPageToken = repeatToken ? "same" : $"page-{id}",
                    }
                )
        );
        await using var services = Services(http);
        var tasks = services.GetRequiredService<GoogleTasksService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => tasks.Occurrences(From, To, default));
        Assert.Equal(code, error.Message);
        Assert.Equal(calls, http.Calls);
    }
}
