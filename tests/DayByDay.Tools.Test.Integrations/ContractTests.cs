using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using DayByDay.Tools.Integrations;
using Xunit;

namespace DayByDay.Tools.Test.Integrations;

public sealed class ContractTests
{
    private sealed class Scripted(Func<HttpRequestMessage, int, HttpResponseMessage> reply)
        : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(reply(request, ++Calls));
    }

    private static HttpResponseMessage Json(object payload) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(payload) };

    private static Grant Access =>
        new()
        {
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1),
            Client = "test",
            Access = "example",
            Scopes = [DayByDay.Tools.Integrations.Authorization.GoogleScopes],
        };

    [Fact]
    public async Task GoogleReplacesOnlyRemoteSnapshotAfterGoneAndPaginates()
    {
        using var script = new Scripted(
            (request, call) =>
            {
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                var query = request.RequestUri!.Query;
                if (call == 1)
                {
                    Assert.Contains("syncToken=expired", query);
                    return new(HttpStatusCode.Gone);
                }
                Assert.DoesNotContain("syncToken", query);
                if (call == 2)
                {
                    return Json(
                        new { items = new[] { new { id = "1", etag = "a" } }, nextPageToken = "p+q" }
                    );
                }

                Assert.Contains("pageToken=p%2Bq", query);
                return Json(
                    new
                    {
                        items = new[] { new { id = "1", etag = "b" }, new { id = "2", etag = "c" } },
                        nextSyncToken = "fresh",
                    }
                );
            }
        );
        using var http = new HttpClient(script);
        var snapshot = new CalendarDelta(
            new Dictionary<Occurrence, RemoteEvent>
            {
                [new("google", "work", "prev", "")] = new("v1", "old"),
            },
            "expired"
        );
        var google = new GoogleCalendar(http, Access);
        var fresh = await google.FetchAsync("work", snapshot, default);
        Assert.Single(snapshot.Events);
        Assert.Equal("fresh", fresh.Cursor);
        Assert.Equal(2, fresh.Events.Count);
        Assert.Equal("b", fresh.Events[new("google", "work", "1", "")].ETag);
        await Assert.ThrowsAsync<ProviderError>(() => google.FetchAsync("other", snapshot, default));
        Assert.Equal(3, script.Calls);
    }
}
