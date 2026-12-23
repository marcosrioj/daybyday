using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Google;
using DayByDay.Planning.Business.TaskItem.Sync;
using Microsoft.AspNetCore.WebUtilities;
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

    private sealed class Transport(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public int Calls { get; private set; }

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

    private static GoogleCalendar Adapter(Transport http, string? token = "fixture") =>
        new(new HttpClient(http, disposeHandler: false), new FakePlanningCredentials(token));

    private static HttpResponseMessage Reply(object body) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    [Fact]
    public async Task NoCredentialsMeansNoRequest()
    {
        using var http = new Transport(_ => throw new InvalidOperationException());
        var calendar = Adapter(http, token: null);
        Assert.Null(await calendar.ReadAll(default));
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Create(Draft, default));
        Assert.Equal("provider_reconnect", error.Message);
        var detail = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Get(Id, default));
        Assert.Equal("provider_reconnect", detail.Message);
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
            Assert.Contains("attendees(email,displayName,responseStatus,optional)", fields);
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
        var item = (await Adapter(http).Get(Instance, default)).ToRemote();
        Assert.Equal(Instance, item.Id);
        Assert.Equal(Id, item.SeriesId);
        Assert.Equal(new DateTimeOffset(2027, 1, 9, 17, 0, 0, TimeSpan.Zero), item.Start!.Utc);
        Assert.Equal(new DateTimeOffset(2026, 3, 8, 16, 0, 0, TimeSpan.Zero), item.OriginalStart!.Utc);
        Assert.Equal("https://calendar.google.com/calendar/event?eid=fixture", item.WebLink);
        Assert.True(item.Completed);
        Assert.False(item.ReadOnly);
        Assert.Equal(1, http.Calls);
    }

    private static object Meeting(
        string id,
        string? hangoutLink,
        params (string Type, string Uri)[] points
    ) =>
        new
        {
            id,
            etag = Etag,
            summary = "Meeting",
            organizer = new { self = true },
            start = new { dateTime = "2026-03-08T09:00:00-07:00", timeZone = Zone },
            end = new { dateTime = "2026-03-08T10:00:00-07:00" },
            hangoutLink,
            conferenceData = points.Length == 0
                ? null
                : new
                {
                    entryPoints = points.Select(point => new
                    {
                        entryPointType = point.Type,
                        uri = point.Uri,
                    }),
                },
        };

    // Zoom, Teams and Webex add themselves to an event as conference data. Only Meet also fills hangoutLink.
    [Fact]
    public async Task TheMeetingLinkIsTheVideoEntryOfTheConference()
    {
        const string zoom = "https://us02web.zoom.us/j/5551234567?pwd=sample";
        const string meet = "https://meet.google.com/abc-defg-hij";
        using var http = new Transport(request =>
        {
            Assert.Contains(
                "conferenceData/entryPoints(entryPointType,uri)",
                QueryHelpers.ParseQuery(request.RequestUri!.Query)["fields"].ToString()
            );
            return Reply(
                new
                {
                    items = new[]
                    {
                        Meeting("zoom", null, ("phone", "tel:+1-555-0100"), ("video", zoom)),
                        Meeting("meet", meet, ("video", meet)),
                        Meeting("older", meet),
                        Meeting(
                            "unsafe",
                            null,
                            ("video", "http://meeting.example.test/1"),
                            ("video", "https://user@meeting.example.test/1")
                        ),
                        Meeting("none", null),
                    },
                }
            );
        });
        var links = (await Adapter(http).ReadAll(default))!.ToDictionary(
            item => item.Id,
            item => item.ToRemote().MeetingLink
        );
        Assert.Equal((zoom, meet, meet), (links["zoom"], links["meet"], links["older"]));
        Assert.Null(links["unsafe"]);
        Assert.Null(links["none"]);
    }

    [Theory]
    [InlineData("cancelled", Id, 404, "calendar_event_missing")]
    [InlineData("confirmed", Instance, 502, "provider_unavailable")]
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
        var calendar = Adapter(http);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Get(Id, default));
        Assert.Equal(expectedError, error.Message);
        Assert.Equal(expectedStatus, error.Status);
    }

    [Fact]
    public async Task DetailRejectsInvalidIdsAndHonoursCancellationBeforeSending()
    {
        using var http = new Transport(_ => throw new InvalidOperationException());
        var calendar = Adapter(http);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Get("../other", default));
        Assert.Equal("invalid_calendar_event", error.Message);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            calendar.Get(Id, new CancellationToken(canceled: true))
        );
        Assert.Equal(0, http.Calls);
    }

    [Fact]
    public async Task ReadsSeriesExceptionsAndCancellationsAcrossPages()
    {
        using var http = new Transport(request =>
        {
            var query = QueryHelpers.ParseQuery(request.RequestUri!.Query);
            Assert.Equal("false", query["singleEvents"].ToString());
            Assert.Equal("true", query["showDeleted"].ToString());
            if (!query.TryGetValue("pageToken", out var token))
            {
                return Reply(
                    new
                    {
                        items = new object[]
                        {
                            new
                            {
                                id = Id,
                                etag = Etag,
                                summary = "Trip",
                                htmlLink = "https://calendar.google.com.example.org/event",
                                hangoutLink = "javascript:void(0)",
                                start = new { date = "2026-03-08" },
                                end = new { date = "2026-03-10" },
                                recurrence = new[] { "EXDATE:20260309", "RRULE:FREQ=DAILY" },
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
                    items = new object[]
                    {
                        new
                        {
                            id = Instance,
                            etag = Etag,
                            status = "cancelled",
                            recurringEventId = Id,
                            originalStartTime = new { dateTime = "2026-03-08T09:00:00-07:00" },
                        },
                        new
                        {
                            id = "meeting",
                            etag = Etag,
                            summary = "Meeting",
                            organizer = new { self = true },
                            start = new { dateTime = "2026-03-08T09:00:00-07:00", timeZone = Zone },
                            end = new { dateTime = "2026-03-08T10:00:00-07:00" },
                            reminders = new
                            {
                                useDefault = false,
                                overrides = new[] { new { method = "popup", minutes = 15 } },
                            },
                            attendees = new[]
                            {
                                new { email = "guest@example.com", responseStatus = "accepted" },
                            },
                        },
                    },
                }
            );
        });
        var events = (await Adapter(http).ReadAll(default))!.Select(item => item.ToRemote()).ToArray();
        Assert.Equal(2, http.Calls);
        Assert.Equal([Id, Instance, "meeting"], events.Select(item => item.Id));
        Assert.Equal(Day, events[0].Start!.Date);
        Assert.Equal("RRULE:FREQ=DAILY", events[0].RecurrenceRule);
        Assert.True(events[0].ReadOnly);
        Assert.Null(events[0].WebLink);
        Assert.Null(events[0].MeetingLink);
        Assert.True(events[1].Cancelled);
        Assert.Equal(Id, events[1].SeriesId);
        Assert.False(events[2].ReadOnly);
        Assert.Equal("custom", events[2].ReminderMode);
        Assert.Equal(new CalendarReminderDto("popup", 15), Assert.Single(events[2].Reminders));
        Assert.Equal("guest@example.com", Assert.Single(events[2].Attendees).Email);
        Assert.Equal(16, events[2].Start!.Utc!.Value.Hour);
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
        var calendar = Adapter(http);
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
        await calendar.Delete(Instance, Etag, default);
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
        Assert.Equal(Id, await Adapter(http).Update(Id, edit, default));
        Assert.Equal(2, http.Calls);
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
        Assert.Equal(Id, await Adapter(http).Create(draft, default));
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
        var draft = Draft with
        {
            Recurrence = frequency,
            RecurrenceCount = count,
            RecurrenceUntil = count == null ? Day.AddMonths(6) : null,
        };
        Assert.Equal(Id, await Adapter(http).Create(draft, default));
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
        var calendar = Adapter(http);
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
        Assert.Equal("event_read_only", error.Message);
        Assert.Equal(Instance, await calendar.Update(Instance, edit, default));
        Assert.Equal(3, http.Calls);
    }

    [Fact]
    public async Task InvalidRecurrenceAndDetailedFieldsFailBeforeContactingGoogle()
    {
        using var http = new Transport(_ => throw new InvalidOperationException());
        var calendar = Adapter(http);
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
    public async Task RejectsInvalidSchedulesPathsAndWildcardEtagsBeforeCallingGoogle()
    {
        using var http = new Transport(_ => throw new InvalidOperationException());
        var calendar = Adapter(http);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.Create(Draft with { EndDate = Day }, default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.Create(Draft with { Recurrence = "HOURLY" }, default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Delete("../other", Etag, default));
        await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Delete(Id, "*", default));
        await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Delete(Id, "W/\"v1\"", default));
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
                return Reply(entry);
            });
            var calendar = Adapter(http);
            var edit = new CalendarUpdateRequestDto(Etag, Id, "Updated", "", Zone, Day);
            var update = await Assert.ThrowsAsync<ApiErrorException>(() =>
                calendar.Update(Id, edit, default)
            );
            var delete = await Assert.ThrowsAsync<ApiErrorException>(() =>
                calendar.Delete(Id, Etag, default)
            );
            Assert.Equal("event_read_only", update.Message);
            Assert.Equal("event_read_only", delete.Message);
            Assert.Equal(2, http.Calls);
        }
    }

    [Theory]
    [InlineData(null, Etag, "confirmed")]
    [InlineData(Id, Etag, "confirmed")]
    [InlineData(Instance, "\"v2\"", "confirmed")]
    [InlineData(Instance, Etag, "cancelled")]
    public async Task ChangedOrCancelledEventsCannotBeEditedOrDeleted(string? id, string etag, string status)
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
        var calendar = Adapter(http);
        var stale = await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.Update(Instance, new(Etag, Instance, "After", "", Zone, Day), default)
        );
        Assert.Equal(409, stale.Status);
        var delete = await Assert.ThrowsAsync<ApiErrorException>(() =>
            calendar.Delete(Instance, Etag, default)
        );
        Assert.Equal(409, delete.Status);
        Assert.Equal(2, http.Calls);
    }

    // Google keeps a deleted event as a cancelled one. A cancelled date of a series only says which date it was.
    [Fact]
    public async Task ADeletedEventComesBackWithTheFieldsThatThisAppKeeps()
    {
        var series = new
        {
            id = Id,
            status = "cancelled",
            recurrence = new[] { "EXDATE;VALUE=DATE:20260309", "RRULE:FREQ=DAILY" },
        };
        var date = new
        {
            id = Instance,
            status = "cancelled",
            recurringEventId = Id,
            originalStartTime = new { date = Day },
        };
        foreach (var (id, held) in new (string, object)[] { (Id, series), (Instance, date) })
        {
            JsonElement? body = null;
            using var http = new Transport(request =>
            {
                Assert.EndsWith("/" + id, request.RequestUri!.AbsolutePath);
                if (request.Method == HttpMethod.Get)
                {
                    return Reply(held);
                }
                Assert.Equal(HttpMethod.Patch, request.Method);
                Assert.Empty(request.Headers.IfMatch);
                body = JsonSerializer.SerializeToElement(Assert.IsType<JsonContent>(request.Content).Value);
                return Reply(new { id });
            });
            var edit = new CalendarUpdateRequestDto(
                "",
                id,
                "Back",
                "Notes",
                Zone,
                Day,
                Visibility: "private"
            );
            var repeat = id == Id ? new RepeatChange("RRULE:FREQ=WEEKLY") : null;
            await Adapter(http).Restore(id, edit, repeat, default);
            Assert.Equal(2, http.Calls);
            string? Text(string name) =>
                body!.Value.TryGetProperty(name, out var value) ? value.ToString() : null;
            Assert.Equal(
                ("confirmed", "Back", "Notes"),
                (Text("status"), Text("summary"), Text("description"))
            );
            Assert.Equal("2026-03-08", body!.Value.GetProperty("start").GetProperty("date").GetString());
            Assert.Equal(id == Id ? "private" : null, Text("visibility"));
            Assert.Equal(
                id == Id ? "[\"RRULE:FREQ=WEEKLY\",\"EXDATE;VALUE=DATE:20260309\"]" : null,
                Text("recurrence")
            );
            Assert.Null(Text("attendees"));
        }
    }

    [Fact]
    public async Task OnlyADeletedEventIsBroughtBack()
    {
        var calls = new List<HttpMethod>();
        HttpResponseMessage held = Reply(
            new
            {
                id = Id,
                etag = Etag,
                status = "confirmed",
            }
        );
        using var http = new Transport(request =>
        {
            calls.Add(request.Method);
            return held;
        });
        var credentials = new FakePlanningCredentials();
        var provider = new GooglePlanningProvider(new(new(http), credentials), Adapter(http), credentials);
        var push = new EventPush(Id, new("", Id, "Back", "", Zone, Day));
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => provider.RestoreEvent(push, default));
        Assert.Equal(409, error.Status);
        held = new(HttpStatusCode.NotFound);
        Assert.Null(await provider.RestoreEvent(push, default));
        Assert.Equal([HttpMethod.Get, HttpMethod.Get], calls);
    }

    // An ID cannot be used twice. The event that has it was made by a create whose answer was lost, or was deleted.
    [Theory]
    [InlineData("confirmed", "POST GET")]
    [InlineData("cancelled", "POST GET GET PATCH GET")]
    public async Task ACreateFindsTheEventThatHasItsId(string status, string expected)
    {
        var calls = new List<string>();
        using var http = new Transport(request =>
        {
            calls.Add(request.Method.Method);
            if (request.Method == HttpMethod.Post)
            {
                return new(HttpStatusCode.Conflict);
            }
            if (request.Method == HttpMethod.Patch)
            {
                status = "confirmed";
            }
            return Reply(
                new
                {
                    id = Id,
                    etag = Etag,
                    status,
                }
            );
        });
        var credentials = new FakePlanningCredentials();
        var provider = new GooglePlanningProvider(new(new(http), credentials), Adapter(http), credentials);
        Assert.Equal(new Created(Id, Etag), await provider.CreateEvent(new(Draft, null), default));
        Assert.Equal(expected, string.Join(' ', calls));
    }

    [Theory]
    [InlineData(401, 503, "provider_reconnect")]
    [InlineData(403, 422, "provider_denied")]
    [InlineData(404, 404, "calendar_event_missing")]
    [InlineData(412, 409, "revision_conflict")]
    [InlineData(429, 503, "provider_busy")]
    [InlineData(500, 502, "provider_unavailable")]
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
        var calendar = Adapter(http);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => calendar.Create(Draft, default));
        Assert.Equal(expectedStatus, error.Status);
        Assert.Equal(expectedCode, error.Message);
        Assert.Equal(1, http.Calls);
    }
}
