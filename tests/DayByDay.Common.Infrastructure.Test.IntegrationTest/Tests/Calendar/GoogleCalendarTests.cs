using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Planning.Business.TaskItem.Service;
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

        public PlanningChangeLog Log { get; } = new();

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
            .AddSingleton<IChangeLog>(http.Log)
            .AddSingleton<IHttpClientFactory>(http)
            .BuildServiceProvider();

    private static HttpResponseMessage Reply(object body) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    [Fact]
    public async Task NoCredentialsMeansNoProviderOrLocalFallback()
    {
        using var http = new Transport(_ => throw new InvalidOperationException());
        await using var services = Services(http, token: null);
        var calendar = services.GetRequiredService<CalendarService>();
        var page = await calendar.List(Day, Day.AddDays(1), Zone, default);
        Assert.False(page.Connected);
        Assert.Empty(page.Events);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Create(Draft, default));
        Assert.Equal("google_reconnect", error.Message);
        var detail = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Get(Id, default));
        Assert.Equal("google_reconnect", detail.Message);
        Assert.Equal(0, http.Calls);
    }

    [Fact]
    public async Task DetailReadsTheExactMovedOccurrenceWithoutAWindowOrWrite()
    {
        using var http = new Transport(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(
                $"/calendar/v3/calendars/primary/events/{Instance}",
                request.RequestUri!.AbsolutePath
            );
            var query = QueryHelpers.ParseQuery(request.RequestUri.Query);
            Assert.Single(query);
            var fields = query["fields"].ToString();
            Assert.Contains("attendees(responseStatus)", fields);
            Assert.Contains("originalStartTime", fields);
            Assert.Contains("extendedProperties/private", fields);
            return Reply(
                new
                {
                    id = Instance,
                    etag = Etag,
                    status = "confirmed",
                    recurringEventId = Id,
                    originalStartTime = new { dateTime = "2026-03-08T09:00:00-07:00" },
                    start = new { dateTime = "2027-01-09T09:00:00-08:00", timeZone = Zone },
                    end = new { dateTime = "2027-01-09T10:00:00-08:00" },
                    organizer = new { self = true },
                    extendedProperties = new { @private = new { dayByDayCompleted = Instance } },
                    htmlLink = "https://calendar.google.com/calendar/event?eid=fixture",
                }
            );
        });
        await using var services = Services(http);
        var item = await services.GetRequiredService<CalendarService>().Get(Instance, default);
        Assert.Equal(Instance, item.Id);
        Assert.Equal(Id, item.SeriesId);
        Assert.Equal(new DateTimeOffset(2027, 1, 9, 17, 0, 0, TimeSpan.Zero), item.StartUtc);
        Assert.Equal("https://calendar.google.com/calendar/event?eid=fixture", item.WebLink);
        Assert.True(item.Completed);
        Assert.False(item.ReadOnly);
        Assert.Equal(1, http.Calls);
        Assert.Empty(http.Log.Entries);
    }

    [Fact]
    public async Task DetailKeepsTheSeriesMasterReadOnly()
    {
        using var http = new Transport(_ =>
            Reply(
                new
                {
                    id = Id,
                    etag = Etag,
                    recurrence = new[] { "RRULE:FREQ=WEEKLY" },
                    start = new { date = "2026-03-08" },
                    end = new { date = "2026-03-09" },
                    organizer = new { self = true },
                }
            )
        );
        await using var services = Services(http);
        var item = await services.GetRequiredService<CalendarService>().Get(Id, default);
        Assert.True(item.Recurring);
        Assert.True(item.ReadOnly);
    }

    [Theory]
    [InlineData("cancelled", Id, 404, "calendar_event_missing")]
    [InlineData("confirmed", Instance, 502, "google_calendar_unavailable")]
    public async Task DetailRejectsCancelledAndMismatchedEvents(
        string status,
        string id,
        int expectedStatus,
        string expectedError
    )
    {
        using var http = new Transport(_ =>
            Reply(
                new
                {
                    id,
                    status,
                    etag = Etag,
                    start = new { date = "2026-03-08" },
                    end = new { date = "2026-03-09" },
                    organizer = new { self = true },
                }
            )
        );
        await using var services = Services(http);
        var calendar = services.GetRequiredService<CalendarService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Get(Id, default));
        Assert.Equal(expectedError, error.Message);
        Assert.Equal(expectedStatus, error.Status);
    }

    [Fact]
    public async Task DetailRejectsInvalidIdsAndHonoursCancellationBeforeSending()
    {
        using var http = new Transport(_ => throw new InvalidOperationException());
        await using var services = Services(http);
        var calendar = services.GetRequiredService<CalendarService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Get("../other", default));
        Assert.Equal("invalid_calendar_event", error.Message);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            calendar.Get(Id, new CancellationToken(canceled: true))
        );
        Assert.Equal(0, http.Calls);
    }

    [Fact]
    public async Task FollowsPageTokensAcrossDstAndKeepsExclusiveDatesAndExpandedOccurrences()
    {
        using var http = new Transport(request =>
        {
            var query = QueryHelpers.ParseQuery(request.RequestUri!.Query);
            Assert.Equal("true", query["singleEvents"].ToString());
            var fields = query["fields"].ToString();
            Assert.Contains("attendees(responseStatus)", fields);
            Assert.DoesNotContain("email", fields);
            Assert.Contains("reminders", fields);
            Assert.Contains("originalStartTime", fields);
            Assert.Contains("extendedProperties/private", fields);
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
                                htmlLink = "https://calendar.google.com.example.org/event",
                                hangoutLink = "javascript:void(0)",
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
                            originalStartTime = new { dateTime = "2026-03-08T09:00:00-07:00" },
                            summary = "Recurring",
                            organizer = new { self = true },
                            start = new { dateTime = "2026-03-08T09:00:00-07:00", timeZone = Zone },
                            end = new { dateTime = "2026-03-08T10:00:00-07:00" },
                            location = "Library",
                            colorId = "4",
                            transparency = "transparent",
                            visibility = "private",
                            reminders = new
                            {
                                useDefault = false,
                                overrides = new[] { new { method = "popup", minutes = 15 } },
                            },
                            htmlLink = "https://calendar.google.com/calendar/event?eid=fixture",
                            hangoutLink = "https://meet.google.com/fixture",
                            attendees = new[]
                            {
                                new { responseStatus = "accepted" },
                                new { responseStatus = "tentative" },
                            },
                        },
                    },
                }
            );
        });
        await using var services = Services(http);
        var calendar = services.GetRequiredService<CalendarService>();
        var page = await calendar.List(Day, Day.AddDays(1), Zone, default);
        Assert.True(page.Connected);
        Assert.Equal(2, http.Calls);
        Assert.Equal(2, page.Events.Length);
        var allDay = page.Events[0];
        Assert.Equal(Day, allDay.DueDate);
        Assert.Equal(Day.AddDays(2), allDay.EndDate);
        Assert.True(allDay.ReadOnly);
        Assert.False(allDay.Completed);
        Assert.Null(allDay.WebLink);
        Assert.Null(allDay.MeetingLink);
        Assert.Equal("default", allDay.ReminderMode);
        Assert.Empty(allDay.Reminders);
        var meeting = page.Events[1];
        Assert.Equal(Instance, meeting.Id);
        Assert.True(meeting.Recurring);
        Assert.Equal(Id, meeting.SeriesId);
        Assert.Equal(Zone, meeting.Zone);
        Assert.Equal("Library", meeting.Location);
        Assert.Equal("4", meeting.ColorId);
        Assert.Equal("transparent", meeting.Transparency);
        Assert.Equal("private", meeting.Visibility);
        Assert.Equal("custom", meeting.ReminderMode);
        Assert.Equal(new CalendarReminderDto("popup", 15), Assert.Single(meeting.Reminders));
        Assert.Equal("https://calendar.google.com/calendar/event?eid=fixture", meeting.WebLink);
        Assert.Equal("https://meet.google.com/fixture", meeting.MeetingLink);
        Assert.Equal(2, meeting.AttendeeCount);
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
                var fields = QueryHelpers.ParseQuery(request.RequestUri!.Query)["fields"].ToString();
                Assert.Contains("summary", fields);
                Assert.Contains("description", fields);
                Assert.Contains("reminders", fields);
                return Reply(
                    new
                    {
                        id = Instance,
                        etag = Etag,
                        recurringEventId = Id,
                        originalStartTime = new { date = Day },
                        organizer = new { self = true },
                        summary = "Appointment",
                        start = new { date = Day },
                        end = new { date = Day.AddDays(1) },
                        location = "Lobby",
                        reminders = new
                        {
                            useDefault = false,
                            overrides = new[] { new { method = "email", minutes = 30 } },
                        },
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
        var calendar = services.GetRequiredService<CalendarService>();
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
        Assert.Equal(
            ["event_create", "event_update", "event_delete"],
            http.Log.Entries.Select(entry => entry.Action)
        );
        Assert.Equal($"primary event={Id}", http.Log.Entries[0].Target);
        Assert.Empty(http.Log.Entries[0].Changes);
        var changed = http.Log.Entries[1];
        Assert.Equal($"primary event={Instance}", changed.Target);
        Assert.Contains(new FieldChange("Start date", "2026-03-08", null), changed.Changes);
        Assert.Contains(new FieldChange("Start time", null, "2026-03-08 16:00:00 UTC"), changed.Changes);
        Assert.Contains(new FieldChange("Title", "Appointment", "Updated"), changed.Changes);
        Assert.DoesNotContain(changed.Changes, change => change.Field is "Location" or "Reminders");
        var deleted = http.Log.Entries[2].Changes;
        Assert.Contains(new FieldChange("Title", "Appointment", null), deleted);
        Assert.Contains(new FieldChange("Reminders", "Email 30 min before", null), deleted);
        Assert.Contains(new FieldChange("Location", "Lobby", null), deleted);
        Assert.All(deleted, change => Assert.Null(change.After));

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
        foreach (var field in new[] { "location", "colorId", "transparency", "visibility", "reminders" })
        {
            Assert.False(patch.TryGetProperty(field, out _));
        }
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

    [Theory]
    [InlineData(Id)]
    [InlineData(Instance)]
    public async Task CompletesAndReopensOnlyTheSelectedEventWithAPrivateMarker(string id)
    {
        string? marker = null;
        object Entry(string eventId) =>
            new
            {
                id = eventId,
                etag = Etag,
                recurringEventId = eventId == Id ? null : Id,
                originalStartTime = eventId == Id ? null : new { date = Day.AddDays(-1) },
                start = new { date = Day },
                end = new { date = Day.AddDays(1) },
                organizer = new { self = true },
                extendedProperties = new
                {
                    @private = new { dayByDayCompleted = marker, unrelated = "preserve" },
                    shared = new { dayByDayCompleted = eventId },
                },
            };
        using var http = new Transport(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/events", StringComparison.Ordinal))
            {
                // Even a copied marker must not apply to another occurrence.
                return Reply(
                    new { accessRole = "owner", items = new[] { Entry(id), Entry(Id + "_20260309") } }
                );
            }
            Assert.EndsWith("/" + id, path);
            if (request.Method == HttpMethod.Get)
            {
                var fields = QueryHelpers.ParseQuery(request.RequestUri.Query)["fields"].ToString();
                Assert.Contains("recurrence", fields);
                Assert.Contains("recurringEventId", fields);
                Assert.Contains("originalStartTime", fields);
                Assert.Contains("extendedProperties/private", fields);
                return Reply(Entry(id));
            }
            Assert.Equal(HttpMethod.Patch, request.Method);
            Assert.Equal(Etag, Assert.Single(request.Headers.IfMatch).Tag);
            var body = JsonSerializer.SerializeToElement(Assert.IsType<JsonContent>(request.Content).Value);
            var properties = Assert.Single(body.EnumerateObject());
            Assert.Equal("extendedProperties", properties.Name);
            var scope = Assert.Single(properties.Value.EnumerateObject());
            Assert.Equal("private", scope.Name);
            var property = Assert.Single(scope.Value.EnumerateObject());
            Assert.Equal("dayByDayCompleted", property.Name);
            marker = property.Value.GetString();
            return Reply(new { id });
        });
        await using var services = Services(http);
        var calendar = services.GetRequiredService<CalendarService>();
        foreach (var completed in new[] { true, false })
        {
            Assert.Equal(id, await calendar.SetCompletion(id, new(Etag, completed), default));
            Assert.Equal(completed ? id : null, marker);
            var page = await calendar.List(Day, Day.AddDays(1), Zone, default);
            Assert.Equal(completed, page.Events[0].Completed);
            Assert.False(page.Events[1].Completed);
        }
        Assert.Equal(6, http.Calls);
        Assert.All(http.Log.Entries, entry => Assert.Equal("event_completion", entry.Action));
        Assert.Equal(
            [new FieldChange("Status", "Open", "Completed"), new FieldChange("Status", "Completed", "Open")],
            http.Log.Entries.Select(entry => Assert.Single(entry.Changes))
        );
    }

    [Fact]
    public async Task ChangingTravelDetailsPreservesDifferentStartAndEndZones()
    {
        var start = new DateTimeOffset(2026, 3, 8, 16, 0, 0, TimeSpan.Zero);
        var end = start.AddHours(5);
        using var http = new Transport(request =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return Reply(
                    new
                    {
                        id = Id,
                        etag = Etag,
                        organizer = new { self = true },
                        summary = "Flight",
                        start = new { dateTime = start, timeZone = Zone },
                        end = new { dateTime = end, timeZone = "America/Toronto" },
                    }
                );
            }
            var body = JsonSerializer.SerializeToElement(Assert.IsType<JsonContent>(request.Content).Value);
            Assert.False(body.TryGetProperty("start", out _));
            Assert.False(body.TryGetProperty("end", out _));
            Assert.Equal("Gate 5", body.GetProperty("location").GetString());
            return Reply(new { id = Id });
        });
        await using var services = Services(http);
        var edit = new CalendarUpdateRequestDto(
            Etag,
            Id,
            "Flight",
            "",
            Zone,
            StartUtc: start,
            EndUtc: end,
            Location: "Gate 5"
        );
        Assert.Equal(Id, await services.GetRequiredService<CalendarService>().Update(Id, edit, default));
        Assert.Equal(
            new FieldChange("Location", null, "Gate 5"),
            Assert.Single(Assert.Single(http.Log.Entries).Changes)
        );
    }

    [Fact]
    public async Task UsesLocalWeekdaysAndInclusiveEndAcrossDaylightSaving()
    {
        // Sunday in UTC, Saturday in Vancouver. The final occurrence is after the spring offset change.
        var start = new DateTimeOffset(2026, 3, 8, 3, 0, 0, TimeSpan.Zero);
        using var http = new Transport(request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            var body = JsonSerializer.SerializeToElement(Assert.IsType<JsonContent>(request.Content).Value);
            Assert.Equal(
                "RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=SA,MO;UNTIL=20260329T065959Z",
                body.GetProperty("recurrence")[0].GetString()
            );
            Assert.Equal(Zone, body.GetProperty("start").GetProperty("timeZone").GetString());
            Assert.Equal(Zone, body.GetProperty("end").GetProperty("timeZone").GetString());
            Assert.Equal("Library", body.GetProperty("location").GetString());
            Assert.Equal("private", body.GetProperty("visibility").GetString());
            Assert.Equal("transparent", body.GetProperty("transparency").GetString());
            Assert.Equal("5", body.GetProperty("colorId").GetString());
            var reminders = body.GetProperty("reminders");
            Assert.False(reminders.GetProperty("useDefault").GetBoolean());
            var overrides = reminders.GetProperty("overrides");
            Assert.Equal(2, overrides.GetArrayLength());
            Assert.Equal("email", overrides[0].GetProperty("method").GetString());
            Assert.Equal(40320, overrides[0].GetProperty("minutes").GetInt32());
            Assert.Equal("popup", overrides[1].GetProperty("method").GetString());
            Assert.Equal(0, overrides[1].GetProperty("minutes").GetInt32());
            Assert.False(body.TryGetProperty("attendees", out _));
            return Reply(new { id = Id });
        });
        await using var services = Services(http);
        var draft = Draft with
        {
            DueDate = null,
            StartUtc = start,
            EndUtc = start.AddHours(1),
            Recurrence = "weekly",
            RecurrenceInterval = 2,
            RecurrenceDays = ["SA", "MO"],
            RecurrenceUntil = new DateOnly(2026, 3, 28),
            Location = "Library",
            Visibility = "private",
            Transparency = "transparent",
            ColorId = "5",
            ReminderMode = "custom",
            Reminders = [new("email", 40320), new("popup", 0)],
        };
        Assert.Equal(Id, await services.GetRequiredService<CalendarService>().Create(draft, default));
    }

    [Theory]
    [InlineData("yearly", 4, "RRULE:FREQ=YEARLY;COUNT=4")]
    [InlineData("monthly", null, "RRULE:FREQ=MONTHLY;UNTIL=20260908")]
    [InlineData("daily", 15, "RRULE:FREQ=DAILY;COUNT=15")]
    public async Task AllDayRulesUseDateOnlyOrCount(string frequency, int? count, string expected)
    {
        using var http = new Transport(request =>
        {
            var body = JsonSerializer.SerializeToElement(Assert.IsType<JsonContent>(request.Content).Value);
            Assert.Equal(expected, body.GetProperty("recurrence")[0].GetString());
            return Reply(new { id = Id });
        });
        await using var services = Services(http);
        var draft = Draft with
        {
            Recurrence = frequency,
            RecurrenceCount = count,
            RecurrenceUntil = count == null ? Day.AddMonths(6) : null,
        };
        Assert.Equal(Id, await services.GetRequiredService<CalendarService>().Create(draft, default));
    }

    [Theory]
    [InlineData("default", true)]
    [InlineData("none", false)]
    public async Task ClearingOptionalFieldsCannotChangeSeriesVisibility(string mode, bool defaults)
    {
        using var http = new Transport(request =>
        {
            if (request.Method == HttpMethod.Get)
            {
                var fields = QueryHelpers.ParseQuery(request.RequestUri!.Query)["fields"].ToString();
                Assert.Contains("recurringEventId", fields);
                Assert.Contains("visibility", fields);
                return Reply(
                    new
                    {
                        id = Instance,
                        etag = Etag,
                        recurringEventId = Id,
                        originalStartTime = new { date = Day },
                        visibility = "public",
                        organizer = new { self = true },
                        location = "Workshop",
                        colorId = "2",
                        reminders = new
                        {
                            useDefault = false,
                            overrides = new[] { new { method = "popup", minutes = 10 } },
                        },
                    }
                );
            }
            Assert.Equal(HttpMethod.Patch, request.Method);
            var body = JsonSerializer.SerializeToElement(Assert.IsType<JsonContent>(request.Content).Value);
            Assert.False(body.TryGetProperty("visibility", out _));
            Assert.Equal("", body.GetProperty("location").GetString());
            Assert.Equal(JsonValueKind.Null, body.GetProperty("colorId").ValueKind);
            Assert.Equal(defaults, body.GetProperty("reminders").GetProperty("useDefault").GetBoolean());
            Assert.Equal(0, body.GetProperty("reminders").GetProperty("overrides").GetArrayLength());
            return Reply(new { id = Instance });
        });
        await using var services = Services(http);
        var calendar = services.GetRequiredService<CalendarService>();
        var edit = new CalendarUpdateRequestDto(
            Etag,
            Instance,
            "Updated",
            "",
            Zone,
            Day,
            Location: "",
            ColorId: "default",
            ReminderMode: mode,
            Visibility: "public"
        );
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.Update(Instance, edit with { Visibility = "private" }, default)
        );
        Assert.Equal("google_calendar_forbidden", error.Message);
        Assert.Equal(Instance, await calendar.Update(Instance, edit, default));
        Assert.Equal(3, http.Calls);
        var changes = Assert.Single(http.Log.Entries).Changes;
        Assert.Contains(new FieldChange("Location", "Workshop", null), changes);
        Assert.Contains(new FieldChange("Colour", "Sage", "Calendar default"), changes);
        Assert.Contains(
            new FieldChange("Reminders", "Pop-up 10 min before", defaults ? "Calendar default" : "None"),
            changes
        );
        Assert.DoesNotContain(changes, change => change.Field == "Visibility");
    }

    [Fact]
    public async Task InvalidRecurrenceAndDetailedFieldsFailBeforeContactingGoogle()
    {
        using var http = new Transport(_ => throw new InvalidOperationException());
        await using var services = Services(http);
        var calendar = services.GetRequiredService<CalendarService>();
        var weekly = Draft with { Recurrence = "weekly" };
        CalendarCreateRequestDto[] invalid =
        [
            Draft with
            {
                RecurrenceCount = 5,
            },
            weekly with
            {
                RecurrenceInterval = 0,
            },
            weekly with
            {
                RecurrenceInterval = 100,
            },
            weekly with
            {
                RecurrenceCount = 1,
            },
            weekly with
            {
                RecurrenceCount = 1000,
            },
            weekly with
            {
                RecurrenceCount = 3,
                RecurrenceUntil = Day.AddMonths(1),
            },
            weekly with
            {
                RecurrenceUntil = Day.AddDays(-1),
            },
            weekly with
            {
                RecurrenceDays = ["MO"],
            },
            weekly with
            {
                RecurrenceDays = ["SU", "SU"],
            },
            weekly with
            {
                RecurrenceDays = ["SU", "MO;COUNT=100"],
            },
            Draft with
            {
                Recurrence = "monthly",
                RecurrenceDays = ["SU"],
            },
            Draft with
            {
                Location = new string('a', 1025),
            },
            Draft with
            {
                Visibility = "other",
            },
            Draft with
            {
                Transparency = "busy",
            },
            Draft with
            {
                ColorId = "12",
            },
            Draft with
            {
                ReminderMode = "other",
            },
            Draft with
            {
                ReminderMode = "custom",
                Reminders = [],
            },
            Draft with
            {
                ReminderMode = "default",
                Reminders = [new("popup", 1)],
            },
            Draft with
            {
                ReminderMode = "custom",
                Reminders = [new("phone", 1)],
            },
            Draft with
            {
                ReminderMode = "custom",
                Reminders = [new("email", 40321)],
            },
            Draft with
            {
                ReminderMode = "custom",
                Reminders = [new("popup", -1)],
            },
            Draft with
            {
                ReminderMode = "custom",
                Reminders = Enumerable.Repeat(new CalendarReminderDto("popup", 1), 6).ToArray(),
            },
        ];
        foreach (var draft in invalid)
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Create(draft, default));
            Assert.Equal("invalid_calendar_event", error.Message);
        }
        Assert.Equal(0, http.Calls);
    }

    [Fact]
    public async Task RejectsInvalidRangesSchedulesPathsAndWildcardEtagsBeforeCallingGoogle()
    {
        using var http = new Transport(_ => throw new InvalidOperationException());
        await using var services = Services(http);
        var calendar = services.GetRequiredService<CalendarService>();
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
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.SetCompletion(Id, new("*", true), default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.SetCompletion(new string('a', 1025), new(Etag, true), default)
        );
        var edit = new CalendarUpdateRequestDto(Etag, Instance, "Updated", "", Zone, Day);
        await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Update(Id, edit, default));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.Update(Instance, edit with { Recurrence = "daily" }, default)
        );
        Assert.Equal(0, http.Calls);
    }

    [Fact]
    public async Task SeriesIncompleteInstancesAndMissingOrganizersAreReadOnlyEvenWithAMatchingEtag()
    {
        object Entry(string? series = null, object? original = null, string[]? recurrence = null) =>
            new
            {
                id = Id,
                etag = Etag,
                organizer = new { self = true },
                start = new { date = Day },
                end = new { date = Day.AddDays(1) },
                recurringEventId = series,
                originalStartTime = original,
                recurrence,
            };
        var original = new { date = Day };
        object[] blocked =
        [
            new
            {
                id = Id,
                etag = Etag,
                start = new { date = Day },
                end = new { date = Day.AddDays(1) },
            },
            Entry(recurrence: ["RRULE:FREQ=DAILY"]),
            Entry(recurrence: []),
            Entry(Id, original),
            Entry("", original),
            Entry(null, original),
            Entry("series"),
            Entry("series", new { timeZone = Zone }),
            Entry("series", original, ["RRULE:FREQ=WEEKLY"]),
        ];
        foreach (var entry in blocked)
        {
            using var http = new Transport(request =>
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                return request.RequestUri!.AbsolutePath.EndsWith("/events", StringComparison.Ordinal)
                    ? Reply(new { accessRole = "owner", items = new[] { entry } })
                    : Reply(entry);
            });
            await using var services = Services(http);
            var calendar = services.GetRequiredService<CalendarService>();
            var page = await calendar.List(Day, Day.AddDays(1), Zone, default);
            Assert.True(Assert.Single(page.Events).ReadOnly);
            var edit = new CalendarUpdateRequestDto(Etag, Id, "Updated", "", Zone, Day);
            var update = await Assert.ThrowsAsync<ApiErrorException>(() =>
                calendar.Update(Id, edit, default)
            );
            var delete = await Assert.ThrowsAsync<ApiErrorException>(() =>
                calendar.Delete(Id, Etag, default)
            );
            var complete = await Assert.ThrowsAsync<ApiErrorException>(() =>
                calendar.SetCompletion(Id, new(Etag, true), default)
            );
            Assert.Equal("google_calendar_forbidden", update.Message);
            Assert.Equal("google_calendar_forbidden", delete.Message);
            Assert.Equal("google_calendar_forbidden", complete.Message);
            Assert.Equal(4, http.Calls);
        }
    }

    [Theory]
    [InlineData(null, Etag, "confirmed")]
    [InlineData(Id, Etag, "confirmed")]
    [InlineData(Instance, "\"v2\"", "confirmed")]
    [InlineData(Instance, Etag, "cancelled")]
    public async Task ChangedOrCancelledEventsCannotBeCompletedOrDeleted(
        string? id,
        string etag,
        string status
    )
    {
        using var http = new Transport(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return Reply(
                new
                {
                    id,
                    etag,
                    status,
                    organizer = new { self = true },
                }
            );
        });
        await using var services = Services(http);
        var calendar = services.GetRequiredService<CalendarService>();
        var stale = await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.SetCompletion(Instance, new(Etag, true), default)
        );
        Assert.Equal(409, stale.Status);
        var delete = await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.Delete(Instance, Etag, default)
        );
        Assert.Equal(409, delete.Status);
        Assert.Equal(2, http.Calls);
        Assert.Empty(http.Log.Entries);
    }

    [Fact]
    public async Task FailedEventWritesNeverLogSuccessfulChanges()
    {
        using var http = new Transport(request =>
            request.Method == HttpMethod.Get
                ? Reply(
                    new
                    {
                        id = Id,
                        etag = Etag,
                        summary = "Before",
                        organizer = new { self = true },
                    }
                )
                : new(HttpStatusCode.PreconditionFailed)
        );
        await using var services = Services(http);
        var calendar = services.GetRequiredService<CalendarService>();
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.Update(Id, new(Etag, Id, "After", "", Zone, Day), default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.SetCompletion(Id, new(Etag, true), default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Delete(Id, Etag, default));
        Assert.Empty(http.Log.Entries);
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
        var calendar = services.GetRequiredService<CalendarService>();
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Create(Draft, default));
        Assert.Equal(expectedStatus, error.Status);
        Assert.Equal(expectedCode, error.Message);
        Assert.Equal(1, http.Calls);
    }
}
