using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Api.Mcp;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

// Clients of the revision 2025-11-25 open with initialize. Those of 2026-07-28 may call server/discover, and name their
// version and capabilities in every request.
public sealed partial class McpTransportTests
{
    private const string Handshake = "2025-11-25";
    private const string Current = "2026-07-28";

    // A request of a client of the current revision. Each one carries its own capabilities.
    private async Task<JsonElement> Modern(
        string method,
        object? parameters = null,
        object? capabilities = null
    )
    {
        var body = JsonSerializer.SerializeToNode(parameters ?? new { })!.AsObject();
        body["_meta"] = JsonSerializer.SerializeToNode(
            new Dictionary<string, object>
            {
                ["io.modelcontextprotocol/protocolVersion"] = Current,
                ["io.modelcontextprotocol/clientInfo"] = new { name = "fixture", version = "1" },
                ["io.modelcontextprotocol/clientCapabilities"] = capabilities ?? new { },
            }
        );
        using var request = new HttpRequestMessage(HttpMethod.Post, McpAccess.Path)
        {
            Content = JsonContent.Create(
                new JsonObject
                {
                    ["jsonrpc"] = "2.0",
                    ["id"] = 1,
                    ["method"] = method,
                    ["params"] = body,
                }
            ),
        };
        request.Headers.Add("MCP-Protocol-Version", Current);
        request.Headers.Add("Mcp-Method", method);
        if (body["name"]?.GetValue<string>() is { } name)
        {
            request.Headers.Add("Mcp-Name", name);
        }
        using var response = await http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, text);
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            text = text.Split('\n').First(line => line.StartsWith("data:", StringComparison.Ordinal))[5..];
        }
        return JsonSerializer.Deserialize<JsonElement>(text).GetProperty("result");
    }

    private Task<JsonElement> Initialize() =>
        Call(
            "initialize",
            new
            {
                protocolVersion = Handshake,
                capabilities = new { },
                clientInfo = new { name = "fixture", version = "1" },
            }
        );

    [Theory]
    [InlineData(null, "", "planning:read planning:write memory:read memory:write activity:write", true)]
    [InlineData(true, "Speak French.", "planning:read planning:write memory:read memory:write", true)]
    [InlineData(true, "", "memory:read memory:write", false)]
    [InlineData(true, "", "messages:email:read messages:email:send", true)]
    [InlineData(false, "Speak French.", "planning:read", false)]
    [InlineData(null, "Speak French.", "activity:read", true)]
    public async Task BothRevisionsReceiveTheInstructionsOfTheirConnection(
        bool? confirmed,
        string rules,
        string permissions,
        bool encrypted
    )
    {
        var scopes = permissions.Split(' ');
        oauth.Confirmed = confirmed;
        access.Rules = rules;
        encryption.Encrypted = encrypted;
        Configure(scopes);
        var opened = await Initialize();
        Assert.Equal(Handshake, opened.GetProperty("protocolVersion").GetString());
        Assert.Equal(
            McpInstructions.Build(confirmed, scopes, rules, encrypted),
            opened.GetProperty("instructions").GetString()
        );

        var found = await Modern("server/discover");
        Assert.Contains(
            Current,
            found.GetProperty("supportedVersions").EnumerateArray().Select(version => version.GetString())
        );
        Assert.Equal(
            opened.GetProperty("instructions").GetString(),
            found.GetProperty("instructions").GetString()
        );
        // The answer belongs to one connection, so no cache may give it to another one.
        Assert.Equal("private", found.GetProperty("cacheScope").GetString());
    }

    // What a client shows about this server, before any tool is used.
    [Fact]
    public async Task TheServerNamesItselfAndSaysWhatTheMemoryIsAndThatItEncryptsTheAnswers()
    {
        Configure("memory:read");
        var about = (await Initialize()).GetProperty("serverInfo");
        Assert.Equal("DayByDay", about.GetProperty("name").GetString());
        var description = about.GetProperty("description").GetString();
        Assert.Contains("The memory is their questions and answers, grouped by tags.", description);
        Assert.Contains("encrypts questions and answers with a key for each user", description);
    }

    [Fact]
    public async Task AToolWorksInBothRevisions()
    {
        Configure("planning:read");
        var arguments = new { zone = "UTC" };
        foreach (
            var result in new[]
            {
                await Call("tools/call", new { name = "today_context", arguments }),
                await Modern("tools/call", new { name = "today_context", arguments }),
            }
        )
        {
            Assert.False(
                result.TryGetProperty("isError", out var failed) && failed.GetBoolean(),
                result.GetRawText()
            );
            Assert.Equal("UTC", result.GetProperty("structuredContent").GetProperty("zone").GetString());
            Assert.Equal("succeeded", activity.Last.Status);
        }
    }

    [Fact]
    public async Task OnlyTheRequestsThatReturnTheInstructionsReadTheRules()
    {
        Configure("planning:read");
        await Call("tools/list", new { });
        await Modern("tools/list");
        await Call("tools/call", new { name = "tasks_list", arguments = new { } });
        Assert.Equal(0, access.SettingsReads);
        await Initialize();
        await Modern("server/discover");
        Assert.Equal(2, access.SettingsReads);
    }
}
