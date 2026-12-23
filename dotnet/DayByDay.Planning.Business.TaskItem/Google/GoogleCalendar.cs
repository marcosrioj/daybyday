using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Sync;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Planning.Business.TaskItem.Google;

// The Google Calendar REST API for the connected account's primary calendar. The sync reaches it through
// GooglePlanningProvider.
internal sealed class GoogleCalendar(HttpClient client, IPlanningCredentials credentials)
{
    private const string Events = "https://www.googleapis.com/calendar/v3/calendars/primary/events";
    private const string TargetFields =
        "id,etag,status,start,end,recurrence,recurringEventId,originalStartTime,visibility,locked,eventType,organizer/self"
        + ",summary,description,location,transparency,colorId,reminders,extendedProperties/private";
    private const string Fields =
        TargetFields
        + ",htmlLink,hangoutLink,conferenceData/entryPoints(entryPointType,uri),created,updated"
        + ",attendees(email,displayName,responseStatus,optional)";
    private const int MaxPages = 20;
    private const int MaxEvents = 2500;

    // Series, single events and exceptions as Google holds them, not expanded into occurrences.
    // Cancelled exceptions are kept because they record a removed occurrence.
    internal async Task<GoogleEvent[]?> ReadAll(CancellationToken ct)
    {
        var token = await credentials.GetAccessToken(GooglePlanningProvider.ProviderId, ct);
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
                ["fields"] = $"nextPageToken,items({Fields})",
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

    public async Task<GoogleEvent> Get(string id, CancellationToken ct) =>
        await Find(id, ct) is { Status: not "cancelled" } item ? item : throw Missing();

    // Also answers an event that was deleted, which Google keeps for a while as a cancelled one.
    public async Task<GoogleEvent> Find(string id, CancellationToken ct)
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
        return item.Status != "cancelled" && string.IsNullOrWhiteSpace(item.Etag)
            ? throw Unavailable()
            : item;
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
        return await Save(request, token, draft.Id, ct);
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
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"{Events}/{id}?fields=id")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.IfMatch.Add(tag);
        return await Save(request, token, id, ct);
    }

    // Brings a cancelled event back under its ID with its guests and its meeting. Nobody edits a cancelled event, so no
    // etag has to match. A cancelled date of a series says nothing about itself, and it follows the visibility of its
    // series.
    public async Task Restore(
        string id,
        CalendarUpdateRequestDto draft,
        RepeatChange? repeat,
        CancellationToken ct
    )
    {
        var body = GoogleEventBody.Update(id, draft);
        var current = await Find(id, ct);
        if (current.Status != "cancelled")
        {
            throw ApiErrorException.Conflict;
        }
        body["status"] = "confirmed";
        if (current.RecurringEventId != null)
        {
            body.Remove("visibility");
        }
        else
        {
            GoogleEventBody.ProtectExistingSettings(body, draft, current);
            if (repeat != null)
            {
                GoogleEventBody.Repeat(body, current, repeat);
            }
        }
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"{Events}/{id}?fields=id")
        {
            Content = JsonContent.Create(body),
        };
        await Save(request, await RequireAccess(ct), id, ct);
    }

    public async Task Delete(string id, string etag, CancellationToken ct)
    {
        var (_, tag, token) = await EnsureEditable(id, etag, ct);
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{Events}/{id}");
        request.Headers.IfMatch.Add(tag);
        using var response = await Send(request, token, ct);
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
            throw new ApiErrorException("event_read_only");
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
        await credentials.GetAccessToken(GooglePlanningProvider.ProviderId, ct)
        ?? throw GoogleErrors.Reconnect();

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
            throw GoogleErrors.From(response.StatusCode, "invalid_calendar_event", "calendar_event_missing");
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

    private static ApiErrorException Missing() => new("calendar_event_missing", 404);

    private static ApiErrorException Limit() => GoogleErrors.Limit();

    private static ApiErrorException Unavailable() => GoogleErrors.Unavailable();
}
