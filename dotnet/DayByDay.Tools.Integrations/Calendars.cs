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

internal sealed class AppleCalendar(HttpClient client, string appleId, string appPassword)
{
    private static readonly XNamespace Dav = "DAV:";
    private static readonly XNamespace Cal = "urn:ietf:params:xml:ns:caldav";
    private static readonly Uri Root = new("https://caldav.icloud.com/");

    private async Task<XDocument> DavAsync(
        Uri url,
        string method,
        int depth,
        string payload,
        CancellationToken ct
    )
    {
        if (appleId.Contains(':') || appPassword.Length != 19 || appPassword.Count(c => c == '-') != 3)
        {
            throw new ProviderError("invalid_app_password");
        }

        using var request = new HttpRequestMessage(
            new HttpMethod(method),
            ProviderHttp.Validate(url, dav: true)
        )
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/xml"),
        };
        request.Headers.Add("Depth", depth.ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(appleId + ":" + appPassword))
        );
        using var response = await client.SendAsync(request, ct);
        ProviderHttp.Check(response);
        if (
            (int)response.StatusCode != 207
            || response.Content.Headers.ContentType?.MediaType is not ("application/xml" or "text/xml")
        )
        {
            throw new ProviderError("invalid_caldav");
        }

        using var reader = XmlReader.Create(
            await response.Content.ReadAsStreamAsync(ct),
            new()
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 4194304,
            }
        );
        var xml = XDocument.Load(reader);
        if (xml.Root?.Name != Dav + "multistatus")
        {
            throw new ProviderError("invalid_caldav");
        }

        return xml;
    }

    private static Uri Href(Uri parent, XElement node) =>
        ProviderHttp.Validate(new Uri(parent, node.Element(Dav + "href")!.Value), dav: true);

    private static IEnumerable<XElement> Properties(XContainer response) =>
        response
            .Descendants(Dav + "propstat")
            .Where(x => x.Element(Dav + "status")?.Value.Contains(" 200 ", StringComparison.Ordinal) == true)
            .Elements(Dav + "prop");

    public async Task<CalendarSource[]> ListAsync(CancellationToken ct)
    {
        var user = await DavAsync(
            Root,
            "PROPFIND",
            0,
            """<propfind xmlns="DAV:"><prop><current-user-principal/></prop></propfind>""",
            ct
        );
        var principal = Href(Root, Properties(user).Elements(Dav + "current-user-principal").Single());
        var homes = await DavAsync(
            principal,
            "PROPFIND",
            0,
            """<propfind xmlns="DAV:"><prop><calendar-home-set xmlns="urn:ietf:params:xml:ns:caldav"/></prop></propfind>""",
            ct
        );
        var home = Href(principal, Properties(homes).Elements(Cal + "calendar-home-set").Single());
        var calendars = await DavAsync(
            home,
            "PROPFIND",
            1,
            """<propfind xmlns="DAV:"><prop><resourcetype/><displayname/></prop></propfind>""",
            ct
        );
        return calendars
            .Descendants(Dav + "response")
            .Where(x => Properties(x).Elements(Dav + "resourcetype").Elements(Cal + "calendar").Any())
            .Select(x => new CalendarSource(
                Href(home, x).AbsoluteUri,
                Properties(x).Elements(Dav + "displayname").SingleOrDefault()?.Value ?? "iCloud"
            ))
            .ToArray();
    }

    public async Task<CalendarDelta> FetchAsync(string id, CancellationToken ct)
    {
        var response = await DavAsync(
            new Uri(id),
            "REPORT",
            1,
            """
            <c:calendar-query xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav">
              <d:prop><d:getetag/><c:calendar-data/></d:prop>
              <c:filter><c:comp-filter name="VCALENDAR"><c:comp-filter name="VEVENT"/></c:comp-filter></c:filter>
            </c:calendar-query>
            """,
            ct
        );
        var result = new Dictionary<Occurrence, RemoteEvent>();
        foreach (var item in response.Descendants(Dav + "response"))
        {
            var values = Properties(item);
            var etag = values.Elements(Dav + "getetag").Single().Value;
            var ics = values.Elements(Cal + "calendar-data").Single().Value;
            foreach (var key in Keys(id, ics))
            {
                if (!result.TryAdd(key, new(etag, ics)))
                {
                    throw new ProviderError("duplicate_event");
                }
            }
        }
        return new(result, null);
    }

    // Keep each series as received. No expansion or execution of alarms, attachments or URLs.
    internal static IEnumerable<Occurrence> Keys(string calendar, string data)
    {
        var unfolded = data.Replace("\r\n", "\n").Replace("\n ", "").Replace("\n\t", "");
        foreach (var chunk in unfolded.Split("BEGIN:VEVENT\n").Skip(1))
        {
            var lines = chunk.Split("\nEND:VEVENT", 2);
            if (lines.Length != 2)
            {
                throw new ProviderError("invalid_event");
            }

            string? Find(string key) =>
                lines[0]
                    .Split('\n')
                    .SingleOrDefault(s =>
                        s.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase)
                        || s.StartsWith(key + ";", StringComparison.OrdinalIgnoreCase)
                    )
                    ?.Split(':', 2)
                    .Last();
            yield return new(
                "icloud",
                calendar,
                Find("UID") ?? throw new ProviderError("invalid_event"),
                Find("RECURRENCE-ID") ?? ""
            );
        }
    }
}
