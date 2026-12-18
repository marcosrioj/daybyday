using System.Net.Http.Headers;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace DayByDay.Tools.Integrations;

internal sealed record CalendarSource(string Id, string Title);

internal sealed record Occurrence(string Source, string Calendar, string Uid, string Instance);

internal sealed record RemoteEvent(string ETag, string Payload);

internal sealed record CalendarDelta(IReadOnlyDictionary<Occurrence, RemoteEvent> Events, string? Cursor);

internal sealed class GoogleCalendar(HttpClient client, Grant grant)
{
    private const string Base = "https://www.googleapis.com/calendar/v3/";
    private const int Limit = 100;

    public async Task<CalendarSource[]> ListAsync(CancellationToken ct)
    {
        var sources = new Dictionary<string, CalendarSource>();
        var page = "";
        for (int i = 0; i < Limit; i++)
        {
            var request = ProviderHttp.Bearer(
                HttpMethod.Get,
                Base + "users/me/calendarList?maxResults=100" + page,
                grant.Access
            );
            var response = await ProviderHttp.JsonAsync(client, request, ct);
            foreach (var item in response.GetProperty("items").EnumerateArray())
            {
                var id = item.Required("id");
                sources[id] = new(id, item.Required("summary"));
            }
            if (response.Optional("nextPageToken") is not { } next)
            {
                return sources.Values.ToArray();
            }

            page = "&pageToken=" + Uri.EscapeDataString(next);
        }
        throw new ProviderError("page_limit");
    }

    // The caller swaps only this source's remote layer after the last page. Local edits stay separate.
    public async Task<CalendarDelta> FetchAsync(string id, CalendarDelta? cache, CancellationToken ct)
    {
        if (cache?.Events.Keys.Any(x => x.Calendar != id || x.Source != "google") == true)
        {
            throw new ProviderError("wrong_calendar");
        }

        var url =
            Base
            + "calendars/"
            + ProviderHttp.Segment(id)
            + "/events?maxResults=250&showDeleted=true&singleEvents=false";
        var items = cache?.Cursor != null ? new Dictionary<Occurrence, RemoteEvent>(cache.Events) : [];
        var query = cache?.Cursor == null ? "" : "&syncToken=" + Uri.EscapeDataString(cache.Cursor);
        var page = "";
        for (int i = 0; i < Limit; i++)
        {
            try
            {
                var request = ProviderHttp.Bearer(HttpMethod.Get, url + query + page, grant.Access);
                var response = await ProviderHttp.JsonAsync(client, request, ct);
                foreach (var item in response.GetProperty("items").EnumerateArray())
                {
                    var eventId = item.Required("id");
                    if (item.Optional("status") == "cancelled")
                    {
                        foreach (var existing in items.Keys.Where(k => k.Uid == eventId).ToArray())
                        {
                            items.Remove(existing);
                        }

                        continue;
                    }
                    var instance = item.TryGetProperty("originalStartTime", out var start)
                        ? start.Optional("dateTime") ?? start.Required("date")
                        : "";
                    items[new("google", id, eventId, instance)] = new(
                        item.Required("etag"),
                        item.GetRawText()
                    );
                }
                if (response.Optional("nextPageToken") is not { } next)
                {
                    return new(items, response.Required("nextSyncToken"));
                }

                page = "&pageToken=" + Uri.EscapeDataString(next);
            }
            catch (ProviderError ex) when (ex.Message == "expired" && query.Length > 0)
            {
                query = page = "";
                items.Clear();
            }
        }
        throw new ProviderError("page_limit");
    }
}
