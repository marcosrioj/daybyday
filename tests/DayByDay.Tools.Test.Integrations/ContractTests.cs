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
            Subject = "owner",
            Scopes = ["resource.invoke", "chatgpt.tokens.use.direct"],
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

    [Theory]
    [InlineData("""["medium","max","ultra"]""", "max")]
    [InlineData("""[{"effort":"high"},{"effort":"xhigh"}]""", "xhigh")]
    [InlineData("""["high","unknown"]""", null)]
    [InlineData("""["persistent"]""", null)]
    public void CatalogDoesNotGuessCapabilities(string levels, string? expected)
    {
        var model = JsonElement.Parse("{\"supported_reasoning_levels\":" + levels + "}");
        Assert.Equal(expected, ChatPlan.Highest(model));
    }

    [Theory]
    [InlineData("""{"order":["a","b"]}""", "ok")]
    [InlineData("""{"order":["a","a"]}""", "invalid_schema")]
    [InlineData("""{"order":["a","unknown"]}""", "invalid_schema")]
    [InlineData("""{"order":["a","b"],"tool":"delete"}""", "invalid_schema")]
    [InlineData("""{"order":["a","b"],"order":["b","a"]}""", "invalid_schema")]
    public void TerminalOnlyAcceptsPermutationOfKnownIds(string text, string expected)
    {
        var message = new
        {
            type = "message",
            role = "assistant",
            status = "completed",
            content = new[] { new { type = "output_text", text } },
        };
        var terminal = JsonSerializer.Serialize(
            new
            {
                type = "response.completed",
                response = new { status = "completed", output = new[] { message } },
            }
        );
        var events = "data: " + terminal + "\n\n";
        if (expected == "ok")
        {
            Assert.Equal(["a", "b"], ChatPlan.ParseStream(events).Order);
        }
        else
        {
            Assert.Equal(expected, Assert.Throws<ProviderError>(() => ChatPlan.ParseStream(events)).Message);
        }
    }

    [Theory]
    [InlineData("response.output_text.delta", "outcome_unknown")]
    [InlineData("response.refusal.done", "refused")]
    [InlineData("response.incomplete", "incomplete")]
    [InlineData("error", "quota")]
    public async Task LostOrRejectedInferenceCannotReplay(string type, string category)
    {
        var profile = new ChatProfile { Client = "test", Subject = "owner" };
        var receipts = new List<PlanReceipt>();
        Task Save()
        {
            receipts.Add(profile.Last!);
            return Task.CompletedTask;
        }
        using var script = new Scripted(
            (request, _) =>
            {
                Assert.Equal("outcome_unknown", receipts.Single().State);
                var payload = JsonSerializer.Serialize(
                    new { type, code = "subscription_sharing_usage_limit_exceeded" }
                );
                return new(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "data: " + payload + "\n\ndata: [DONE]\n\n",
                        Encoding.UTF8,
                        "text/event-stream"
                    ),
                };
            }
        );
        using var http = new HttpClient(script);
        var plan = new ChatPlan(http, Access, TimeProvider.System);
        Task Act() => plan.SuggestAsync(new("test", "test", "high"), profile, Save, default);
        Assert.Equal(category, (await Assert.ThrowsAsync<ProviderError>(Act)).Message);
        Assert.Equal(category, profile.Last?.State);
        Assert.Equal("daily_limit", (await Assert.ThrowsAsync<ProviderError>(Act)).Message);
        Assert.Equal(1, script.Calls);
    }
}
