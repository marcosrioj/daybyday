using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Calendar;

public sealed class GoogleCalendarTests
{
    private const string Zone = "America/Vancouver";
    private const string Id = "65881b33010043cc86e0413b178380a4";
    private const string Etag = "\"v1\"";
    private const string Instance = Id + "_20260308T160000Z";
    private static readonly DateOnly Day = new(2026, 3, 8);
    private static readonly CalendarCreateRequestDto Draft = new(Id, "Test event", "", Zone, Day);

    private sealed class Credentials(string? token) : IGoogleCalendarCredentials
    {
        public ValueTask<string?> GetAccessToken(CancellationToken ct) => ValueTask.FromResult(token);
    }

    private sealed class Transport(Func<HttpRequestMessage, HttpResponseMessage> reply)
        : HttpMessageHandler,
            IHttpClientFactory
    {
        public int Calls { get; private set; }

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Calls++;
            Assert.Equal("https", request.RequestUri!.Scheme);
            Assert.Equal("www.googleapis.com", request.RequestUri.Host);
            Assert.StartsWith("/calendar/v3/calendars/primary/events", request.RequestUri.AbsolutePath);
            Assert.Equal("Bearer fixture", request.Headers.Authorization!.ToString());
            return Task.FromResult(reply(request));
        }
    }

    private static ServiceProvider Services(Transport http, string? token = "fixture") =>
        new ServiceCollection()
            .AddTaskItemBusiness()
            .AddSingleton<IGoogleCalendarCredentials>(new Credentials(token))
            .AddSingleton<IHttpClientFactory>(http)
            .BuildServiceProvider();

    private static HttpResponseMessage Reply(object body) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    [Fact]
    public async Task NoCredentialsMeansNoProviderOrLocalFallback()
    {
        using var http = new Transport(_ => throw new InvalidOperationException());
        await using var services = Services(http, token: null);
        var calendar = services.GetRequiredService<ICalendarService>();
        var page = await calendar.List(Day, Day.AddDays(1), Zone, default);
        Assert.False(page.Connected);
        Assert.Empty(page.Events);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Create(Draft, default));
        Assert.Equal("google_reconnect", error.Message);
        Assert.Equal(0, http.Calls);
    }

    [Fact]
    public async Task FollowsPageTokensAcrossDstAndKeepsExclusiveDatesAndExpandedOccurrences()
    {
        using var http = new Transport(request =>
        {
            var query = QueryHelpers.ParseQuery(request.RequestUri!.Query);
            Assert.Equal("true", query["singleEvents"].ToString());
            Assert.Equal(Zone, query["timeZone"].ToString());
            Assert.Equal("2026-03-08T00:00:00.0000000-08:00", query["timeMin"].ToString());
            Assert.Equal("2026-03-09T00:00:00.0000000-07:00", query["timeMax"].ToString());
            if (!query.TryGetValue("pageToken", out var token))
            {
                return Reply(
                    new
                    {
                        accessRole = "owner",
                        items = new object[]
                        {
                            new { status = "cancelled" },
                            new
                            {
                                id = Id,
                                etag = Etag,
                                summary = "Trip",
                                description = "Private",
                                start = new { date = "2026-03-08" },
                                end = new { date = "2026-03-10" },
                                organizer = new { self = false },
                            },
                        },
                        nextPageToken = "plus+slash/equals=",
                    }
                );
            }
            Assert.Equal("plus+slash/equals=", token.ToString());
            return Reply(
                new
                {
                    accessRole = "owner",
                    items = new[]
                    {
                        new
                        {
                            id = Instance,
                            etag = Etag,
                            recurringEventId = Id,
                            summary = "Recurring",
                            organizer = new { self = true },
                            start = new { dateTime = "2026-03-08T09:00:00-07:00" },
                            end = new { dateTime = "2026-03-08T10:00:00-07:00" },
                        },
                    },
                }
            );
        });
        await using var services = Services(http);
        var calendar = services.GetRequiredService<ICalendarService>();
        var page = await calendar.List(Day, Day.AddDays(1), Zone, default);
        Assert.True(page.Connected);
        Assert.Equal(2, http.Calls);
        Assert.Equal(2, page.Events.Length);
        var allDay = page.Events[0];
        Assert.Equal(Day, allDay.DueDate);
        Assert.Equal(Day.AddDays(2), allDay.EndDate);
        Assert.True(allDay.ReadOnly);
        var meeting = page.Events[1];
        Assert.Equal(Instance, meeting.Id);
        Assert.True(meeting.Recurring);
        Assert.False(meeting.ReadOnly);
        Assert.Equal(TimeSpan.Zero, meeting.StartUtc!.Value.Offset);
        Assert.Equal(16, meeting.StartUtc.Value.Hour);
    }

    [Fact]
    public async Task CreatesAllDayRecurrenceAndEditsOnlyTheSelectedInstance()
    {
        var writes = new List<(HttpMethod Method, string Path, string? Match, JsonElement? Body)>();
        using var http = new Transport(request =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return Reply(
                    new
                    {
                        id = Instance,
                        etag = Etag,
                        recurringEventId = Id,
                        organizer = new { self = true },
                    }
                );
            }

            var json = (request.Content as JsonContent)?.Value;
            writes.Add(
                (
                    request.Method,
                    request.RequestUri!.AbsolutePath,
                    request.Headers.IfMatch.SingleOrDefault()?.Tag,
                    json is null ? null : JsonSerializer.SerializeToElement(json)
                )
            );
            return request.Method == HttpMethod.Delete
                ? new HttpResponseMessage(HttpStatusCode.NoContent)
                : Reply(new { id = request.Method == HttpMethod.Post ? Id : Instance });
        });
        await using var services = Services(http);
        var calendar = services.GetRequiredService<ICalendarService>();
        var instant = new DateTimeOffset(2026, 3, 8, 9, 0, 0, TimeSpan.FromHours(-7));
        var edit = new CalendarUpdateRequestDto(
            Etag,
            Instance,
            "Updated",
            "",
            Zone,
            StartUtc: instant,
            EndUtc: instant.AddHours(1)
        );
        Assert.Equal(Id, await calendar.Create(Draft with { Recurrence = "weekly" }, default));
        Assert.Equal(Instance, await calendar.Update(Instance, edit, default));
        Assert.True(await calendar.Delete(Instance, Etag, default));

        Assert.Equal(3, writes.Count);
        Assert.Equal(HttpMethod.Post, writes[0].Method);
        var post = writes[0].Body!.Value;
        Assert.Equal(Id, post.GetProperty("id").GetString());
        Assert.Equal("2026-03-09", post.GetProperty("end").GetProperty("date").GetString());
        Assert.Equal("RRULE:FREQ=WEEKLY", post.GetProperty("recurrence")[0].GetString());
        Assert.Equal(HttpMethod.Patch, writes[1].Method);
        var patch = writes[1].Body!.Value;
        Assert.False(patch.TryGetProperty("recurrence", out _));
        Assert.False(patch.TryGetProperty("attendees", out _));
        var start = patch.GetProperty("start");
        Assert.Equal(Zone, start.GetProperty("timeZone").GetString());
        Assert.Equal(instant.ToUniversalTime(), start.GetProperty("dateTime").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, start.GetProperty("date").ValueKind);
        Assert.Equal(HttpMethod.Delete, writes[2].Method);
        foreach (var write in writes.Skip(1))
        {
            Assert.EndsWith("/" + Instance, write.Path);
            Assert.Equal(Etag, write.Match);
        }
    }

    [Fact]
    public async Task RejectsInvalidRangesSchedulesPathsAndWildcardEtagsBeforeCallingGoogle()
    {
        using var http = new Transport(_ => throw new InvalidOperationException());
        await using var services = Services(http);
        var calendar = services.GetRequiredService<ICalendarService>();
        await Assert.ThrowsAsync<ApiErrorException>(() => calendar.List(Day, Day.AddDays(63), Zone, default));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.List(Day, Day.AddDays(1), "invalid", default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.Create(Draft with { EndDate = Day }, default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.Create(Draft with { Recurrence = "HOURLY" }, default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Delete("../other", Etag, default));
        await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Delete(Id, "*", default));
        await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Delete(Id, "W/\"v1\"", default));
        Assert.Equal(0, http.Calls);
    }

    [Fact]
    public async Task MissingOrganizerMeansReadOnlyForListingAndBothMutations()
    {
        var entry = new
        {
            id = Id,
            etag = Etag,
            start = new { date = "2026-03-08" },
            end = new { date = "2026-03-09" },
        };
        using var http = new Transport(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return request.RequestUri!.AbsolutePath.EndsWith("/events", StringComparison.Ordinal)
                ? Reply(new { accessRole = "owner", items = new[] { entry } })
                : Reply(entry);
        });
        await using var services = Services(http);
        var calendar = services.GetRequiredService<ICalendarService>();
        var page = await calendar.List(Day, Day.AddDays(1), Zone, default);
        Assert.True(Assert.Single(page.Events).ReadOnly);

        var edit = new CalendarUpdateRequestDto(Etag, Id, "Updated", "", Zone, Day);
        var update = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Update(Id, edit, default));
        var delete = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Delete(Id, Etag, default));
        Assert.Equal("google_calendar_forbidden", update.Message);
        Assert.Equal("google_calendar_forbidden", delete.Message);
        Assert.Equal(3, http.Calls);
    }

    [Fact]
    public async Task RefusesSeriesDeletesAndStaleVersions()
    {
        using var http = new Transport(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Reply(
                new
                {
                    id = Id,
                    etag = Etag,
                    organizer = new { self = true },
                    recurrence = new[] { "RRULE:FREQ=DAILY" },
                }
            );
        });
        await using var services = Services(http);
        var calendar = services.GetRequiredService<ICalendarService>();
        var series = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Delete(Id, Etag, default));
        Assert.Equal("google_calendar_forbidden", series.Message);
        var stale = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Delete(Id, "\"v0\"", default));
        Assert.Equal(409, stale.Status);
        Assert.Equal(2, http.Calls);
    }

    [Theory]
    [InlineData(401, 503, "google_reconnect")]
    [InlineData(403, 422, "google_calendar_forbidden")]
    [InlineData(404, 404, "calendar_event_missing")]
    [InlineData(412, 409, "revision_conflict")]
    [InlineData(429, 503, "google_calendar_busy")]
    [InlineData(500, 502, "google_calendar_unavailable")]
    public async Task ProviderErrorsAreSafeAndNeverTriggerAutomaticRetries(
        int responseCode,
        int expectedStatus,
        string expectedCode
    )
    {
        using var http = new Transport(_ => new HttpResponseMessage((HttpStatusCode)responseCode)
        {
            Content = new StringContent("private provider error"),
        });
        await using var services = Services(http);
        var calendar = services.GetRequiredService<ICalendarService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Create(Draft, default));
        Assert.Equal(expectedStatus, error.Status);
        Assert.Equal(expectedCode, error.Message);
        Assert.Equal(1, http.Calls);
    }
}
