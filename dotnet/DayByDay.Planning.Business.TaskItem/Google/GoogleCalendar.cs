using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Sync;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Planning.Business.TaskItem.Google;

internal sealed class GoogleCalendar(
    HttpClient client,
    IGoogleCalendarCredentials credentials,
    IChangeLog? log = null
)
{
    private const string Events = "https://www.googleapis.com/calendar/v3/calendars/primary/events";
    private const string TargetFields =
        "id,etag,status,start,end,recurrence,recurringEventId,originalStartTime,visibility,locked,eventType,organizer/self"
        + ",summary,description,location,transparency,colorId,reminders,extendedProperties/private";
    private const string Fields = TargetFields + ",htmlLink,hangoutLink,attendees(responseStatus)";
    private const int MaxPages = 20;
    private const int MaxEvents = 2500;

    private sealed record ChangeEntry(
        string Id,
        string? Status,
        string? Summary,
        DateTimeOffset? Created,
        DateTimeOffset? Updated
    );

    private sealed record ChangePage(ChangeEntry[]? Items, string? NextPageToken);

    // Google filters by update time on its side and reports deleted records as cancelled.
    public async Task<CalendarChangePageDto> Changes(DateTimeOffset since, CancellationToken ct)
    {
        var token = await credentials.GetAccessToken(ct);
        if (token == null)
        {
            return new(false, []);
        }
        var query = QueryHelpers.AddQueryString(
            Events,
            new Dictionary<string, string?>
            {
                ["updatedMin"] = since.UtcDateTime.ToString(
                    "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                ["showDeleted"] = "true",
                ["singleEvents"] = "false",
                ["maxResults"] = "250",
                ["fields"] = "nextPageToken,items(id,status,summary,created,updated)",
            }
        );
        var changes = new List<CalendarChangeDto>();
        var url = query;
        for (var i = 0; i < MaxPages; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await Send(request, token, ct);
            var page = await Read<ChangePage>(response, ct);
            foreach (var item in page.Items ?? [])
            {
                if (item.Updated is not { } updated || string.IsNullOrEmpty(item.Id))
                {
                    throw Unavailable();
                }
                if (changes.Count == MaxEvents)
                {
                    throw Limit();
                }
                changes.Add(
                    new(
                        item.Id,
                        item.Summary ?? "",
                        item.Status == "cancelled",
                        item.Created?.ToUniversalTime(),
                        updated.ToUniversalTime()
                    )
                );
            }
            if (string.IsNullOrEmpty(page.NextPageToken))
            {
                return new(true, changes.ToArray());
            }
            url = QueryHelpers.AddQueryString(query, "pageToken", page.NextPageToken);
        }
        throw Limit();
    }

    // Series, single events and exceptions as Google holds them, not expanded into occurrences.
    // Cancelled exceptions are kept because they record a removed occurrence.
    internal async Task<GoogleEvent[]?> ReadAll(CancellationToken ct)
    {
        var token = await credentials.GetAccessToken(ct);
        if (token == null)
        {
            return null;
        }
        var query = QueryHelpers.AddQueryString(
            Events,
            new Dictionary<string, string?>
            {
                ["singleEvents"] = "false",
                ["showDeleted"] = "true",
                ["maxResults"] = "250",
                ["fields"] =
                    $"nextPageToken,items({TargetFields},htmlLink,hangoutLink,created,updated,attendees(email,displayName,responseStatus,optional))",
            }
        );
        var events = new List<GoogleEvent>();
        var url = query;
        for (var i = 0; i < MaxPages; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await Send(request, token, ct);
            var page = await Read<GoogleEvent.Page>(response, ct);
            foreach (var item in page.Items ?? [])
            {
                if (events.Count == MaxEvents)
                {
                    throw Limit();
                }
                events.Add(item);
            }
            if (string.IsNullOrEmpty(page.NextPageToken))
            {
                return events.ToArray();
            }
            url = QueryHelpers.AddQueryString(query, "pageToken", page.NextPageToken);
        }
        throw Limit();
    }

    public async Task<CalendarPageDto> List(DateOnly from, DateOnly to, string zone, CancellationToken ct)
    {
        var query = ListUrl(from, to, zone);
        var token = await credentials.GetAccessToken(ct);
        if (token == null)
        {
            return new(false, []);
        }

        var events = new List<CalendarEventDto>();
        var url = query;
        for (var i = 0; i < MaxPages; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await Send(request, token, ct);
            var page = await Read<GoogleEvent.Page>(response, ct);
            var writable = page.AccessRole is "owner" or "writer";
            foreach (var item in page.Items ?? [])
            {
                if (item.Status == "cancelled")
                {
                    continue;
                }
                if (events.Count == MaxEvents)
                {
                    throw Limit();
                }
                events.Add(item.ToEvent(writable));
            }
            if (string.IsNullOrEmpty(page.NextPageToken))
            {
                return new(true, events.ToArray());
            }
            url = QueryHelpers.AddQueryString(query, "pageToken", page.NextPageToken);
        }

        // Do not present a partial calendar as a complete result.
        throw Limit();
    }

    public async Task<CalendarEventDto> Get(string id, CancellationToken ct)
    {
        CheckId(id);
        ct.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Events}/{id}?fields={Fields}");
        using var response = await Send(request, await RequireAccess(ct), ct);
        var item = await Read<GoogleEvent>(response, ct);
        if (item.Id != id)
        {
            throw Unavailable();
        }
        if (item.Status == "cancelled")
        {
            throw new ApiErrorException("calendar_event_missing", 404);
        }
        // Only the owner's primary calendar is queried. The same per-event rules protect series and guests.
        return item.ToEvent(writable: true);
    }

    private static string ListUrl(DateOnly from, DateOnly to, string zone)
    {
        if (
            from == default
            || to.DayNumber - from.DayNumber is < 1 or > 62
            || !GoogleEventBody.TryZone(zone, out var timeZone)
        )
        {
            throw new ApiErrorException("invalid_calendar_range");
        }
        return QueryHelpers.AddQueryString(
            Events,
            new Dictionary<string, string?>
            {
                ["timeMin"] = Midnight(from, timeZone!),
                ["timeMax"] = Midnight(to, timeZone!),
                ["timeZone"] = zone,
                ["singleEvents"] = "true",
                ["orderBy"] = "startTime",
                ["showDeleted"] = "false",
                ["maxResults"] = "250",
                ["fields"] = $"nextPageToken,accessRole,items({Fields})",
            }
        );
    }

    private static string Midnight(DateOnly date, TimeZoneInfo zone)
    {
        var start = date.ToDateTime(TimeOnly.MinValue);
        // Some zones skip midnight or repeat it when the offset changes.
        while (zone.IsInvalidTime(start))
        {
            start = start.AddMinutes(1);
        }
        var offset = zone.IsAmbiguousTime(start)
            ? zone.GetAmbiguousTimeOffsets(start).Max()
            : zone.GetUtcOffset(start);
        return new DateTimeOffset(start, offset).ToString("O");
    }

    public async Task<string> Create(
        CalendarCreateRequestDto draft,
        CancellationToken ct,
        string? rule = null
    )
    {
        var body = GoogleEventBody.Create(draft, rule);
        var token = await RequireAccess(ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, Events + "?fields=id")
        {
            Content = JsonContent.Create(body),
        };
        var id = await Save(request, token, draft.Id, ct);
        if (log != null)
        {
            await log.Record("event_create", $"primary event={id}");
        }
        return id;
    }

    public async Task<string> Update(
        string id,
        CalendarUpdateRequestDto draft,
        CancellationToken ct,
        RepeatChange? repeat = null
    )
    {
        var body = GoogleEventBody.Update(id, draft);
        var (current, tag, token) = await EnsureEditable(id, draft.Etag, ct, repeat != null);
        GoogleEventBody.ProtectExistingSettings(body, draft, current);
        // A repeat rule belongs to the series. One occurrence never carries its own.
        if (repeat != null && current.RecurringEventId == null)
        {
            GoogleEventBody.Repeat(body, current, repeat);
        }
        var saved = await Patch(id, tag, token, body, ct);
        if (log != null)
        {
            await log.Record(
                "event_update",
                $"primary event={id}",
                GoogleChanges.Event(current, draft, body.ContainsKey("start"))
            );
        }
        return saved;
    }

    public async Task<string> SetCompletion(
        string id,
        CalendarCompletionRequestDto draft,
        CancellationToken ct
    )
    {
        // Google silently truncates extended property values longer than 1024 characters.
        if (draft.Completed && id is { Length: > 1024 })
        {
            throw new ApiErrorException("invalid_calendar_event");
        }
        var (current, tag, token) = await EnsureEditable(id, draft.Etag, ct);
        var body = new JsonObject
        {
            ["extendedProperties"] = new JsonObject
            {
                ["private"] = new JsonObject { [GoogleEvent.CompletionKey] = draft.Completed ? id : null },
            },
        };
        var saved = await Patch(id, tag, token, body, ct);
        if (log != null)
        {
            await log.Record(
                "event_completion",
                $"primary event={id}",
                new FieldChange(
                    "Status",
                    GoogleChanges.Status(current.Completed),
                    GoogleChanges.Status(draft.Completed)
                )
            );
        }
        return saved;
    }

    private async Task<string> Patch(
        string id,
        EntityTagHeaderValue tag,
        string token,
        JsonObject body,
        CancellationToken ct
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"{Events}/{id}?fields=id")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.IfMatch.Add(tag);
        return await Save(request, token, id, ct);
    }

    public async Task<bool> Delete(string id, string etag, CancellationToken ct)
    {
        var (current, tag, token) = await EnsureEditable(id, etag, ct);
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{Events}/{id}");
        request.Headers.IfMatch.Add(tag);
        using var response = await Send(request, token, ct);
        if (log != null)
        {
            await log.Record("event_delete", $"primary event={id}", GoogleChanges.Event(current));
        }
        return true;
    }

    // A watch channel tells this app when the primary calendar changes. Google calls the address with the token it was
    // given. The channel lives for at most a week and has to be renewed.
    public sealed record Channel(string Id, string ResourceId, DateTimeOffset Expires);

    private sealed record ChannelReceipt(string? Id, string? ResourceId, string? Expiration);

    public async Task<Channel> Watch(Guid channelId, string address, string token, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["id"] = channelId.ToString("D"),
            ["type"] = "web_hook",
            ["address"] = address,
            ["token"] = token,
            ["params"] = new JsonObject { ["ttl"] = "604800" },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, Events + "/watch")
        {
            Content = JsonContent.Create(body),
        };
        using var response = await Send(request, await RequireAccess(ct), ct);
        var receipt = await Read<ChannelReceipt>(response, ct);
        if (
            receipt.Id != channelId.ToString("D")
            || string.IsNullOrEmpty(receipt.ResourceId)
            || !long.TryParse(receipt.Expiration, out var millis)
        )
        {
            throw Unavailable();
        }
        return new(receipt.Id, receipt.ResourceId, DateTimeOffset.FromUnixTimeMilliseconds(millis));
    }

    public async Task StopChannel(Guid channelId, string resourceId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "https://www.googleapis.com/calendar/v3/channels/stop"
        )
        {
            Content = JsonContent.Create(
                new JsonObject { ["id"] = channelId.ToString("D"), ["resourceId"] = resourceId }
            ),
        };
        using var response = await Send(request, await RequireAccess(ct), ct);
    }

    private static void CheckId(string id)
    {
        if (
            id is not { Length: > 0 and <= 1200 }
            || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-'))
        )
        {
            throw new ApiErrorException("invalid_calendar_event");
        }
    }

    private static EntityTagHeaderValue CheckTarget(string id, string etag)
    {
        CheckId(id);
        if (
            etag is not { Length: > 2 and <= 512 }
            || !EntityTagHeaderValue.TryParse(etag, out var tag)
            || tag.IsWeak
            || tag.Tag == "*"
        )
        {
            throw new ApiErrorException("invalid_calendar_event");
        }
        return tag;
    }

    private async Task<(GoogleEvent Current, EntityTagHeaderValue Tag, string Token)> EnsureEditable(
        string id,
        string etag,
        CancellationToken ct,
        bool series = false
    )
    {
        // A series ID or protected event may have been submitted outside the editor.
        var tag = CheckTarget(id, etag);
        var token = await RequireAccess(ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Events}/{id}?fields={TargetFields}");
        using var response = await Send(request, token, ct);
        var current = await Read<GoogleEvent>(response, ct);
        if (current.Id != id || current.Etag != tag.Tag || current.Status == "cancelled")
        {
            throw ApiErrorException.Conflict;
        }
        if (current.ReadOnly && !(series && current.EditableSeries))
        {
            throw new ApiErrorException("google_calendar_forbidden");
        }
        return (current, tag, token);
    }

    private async Task<string> Save(HttpRequestMessage request, string token, string id, CancellationToken ct)
    {
        using var response = await Send(request, token, ct);
        var result = await Read<GoogleEvent>(response, ct);
        return result.Id == id ? id : throw Unavailable();
    }

    private async Task<string> RequireAccess(CancellationToken ct) =>
        await credentials.GetAccessToken(ct) ?? throw new ApiErrorException("google_reconnect", 503);

    private async Task<HttpResponseMessage> Send(
        HttpRequestMessage request,
        string token,
        CancellationToken ct
    )
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            var response = await client.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                return response;
            }
            response.Dispose();
            throw response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => new ApiErrorException("google_reconnect", 503),
                HttpStatusCode.Forbidden => new ApiErrorException("google_calendar_forbidden"),
                HttpStatusCode.TooManyRequests => new ApiErrorException("google_calendar_busy", 503),
                HttpStatusCode.BadRequest => new ApiErrorException("invalid_calendar_event"),
                HttpStatusCode.NotFound or HttpStatusCode.Gone => new ApiErrorException(
                    "calendar_event_missing",
                    404
                ),
                HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict => ApiErrorException.Conflict,
                _ => Unavailable(),
            };
        }
        catch (HttpRequestException)
        {
            throw Unavailable();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw Unavailable();
        }
    }

    private static async Task<T> Read<T>(HttpResponseMessage response, CancellationToken ct)
        where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw Unavailable();
        }
        catch (JsonException)
        {
            throw Unavailable();
        }
    }

    private static ApiErrorException Limit() => new("google_calendar_limit");

    private static ApiErrorException Unavailable() => new("google_calendar_unavailable", 502);
}
