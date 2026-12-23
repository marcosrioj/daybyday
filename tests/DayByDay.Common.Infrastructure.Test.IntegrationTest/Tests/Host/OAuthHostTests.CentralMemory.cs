using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Security.Constants;
using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// DayByDay as the central memory of an assistant, from its approval to its calls, on the real pipeline and database.
public sealed partial class OAuthHostTests
{
    private const string Current = "2026-07-28";
    private const string Tools = "tools/call";

    // A request of a client of the current revision, which names its capabilities each time.
    private async Task<JsonElement> Mcp(
        (Guid User, string Token) assistant,
        string method,
        object? parameters = null,
        bool forms = false
    )
    {
        var body = JsonSerializer.SerializeToNode(parameters ?? new { })!.AsObject();
        body["_meta"] = JsonSerializer.SerializeToNode(
            new Dictionary<string, object>
            {
                ["io.modelcontextprotocol/protocolVersion"] = Current,
                ["io.modelcontextprotocol/clientInfo"] = new { name = "fixture", version = "1" },
                ["io.modelcontextprotocol/clientCapabilities"] = forms
                    ? new { elicitation = new { } }
                    : new { },
            }
        );
        using var request = new HttpRequestMessage(HttpMethod.Post, McpAddress.Path(assistant.User))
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
        request.Headers.Host = MachineHost;
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("CF-Connecting-IP", "192.0.2.1");
        request.Headers.Add("MCP-Protocol-Version", Current);
        request.Headers.Add("Mcp-Method", method);
        if (body["name"]?.GetValue<string>() is { } name)
        {
            request.Headers.Add("Mcp-Name", name);
        }
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", assistant.Token);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, text);
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            text = text.Split('\n').First(line => line.StartsWith("data:", StringComparison.Ordinal))[5..];
        }
        return JsonSerializer.Deserialize<JsonElement>(text).GetProperty("result");
    }

    private static object Today(object? answer = null) =>
        answer == null
            ? new { name = "today_context", arguments = new { zone = "UTC" } }
            : new
            {
                name = "today_context",
                arguments = new { zone = "UTC" },
                inputResponses = new { central_memory = answer },
            };

    private static JsonElement Assistant(JsonElement result) =>
        result.GetProperty("structuredContent").GetProperty("assistant");

    private static string? Code(JsonElement result) =>
        result.TryGetProperty("isError", out var failed) && failed.GetBoolean()
            ? JsonSerializer
                .Deserialize<JsonElement>(result.GetProperty("content")[1].GetProperty("text").GetString()!)
                .GetProperty("code")
                .GetString()
            : null;

    private async Task<T> As<T>(Guid user, Func<IServiceProvider, Task<T>> run)
    {
        using var scope = app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ActingUser>().Id = user;
        return await run(scope.ServiceProvider);
    }

    // A connection from before the question existed has neither an answer nor a date.
    private Task<int> ForgetTheAnswer(Guid user) => As(user, async services =>
        {
            await using var db = await services
                .GetRequiredService<IDbContextFactory<SecurityDbContext>>()
                .CreateDbContextAsync();
            return await db
                .OAuthGrants.Where(row => row.UserId == user)
                .ExecuteUpdateAsync(set =>
                    set.SetProperty(row => row.CentralMemory, (bool?)null)
                        .SetProperty(row => row.CentralMemoryAskedUtc, (DateTimeOffset?)null)
                );
        });

    [PlanningFact]
    public async Task AConfirmedAssistantReadsTheMemoryBeforeItSavesThere()
    {
        var user = Guid.NewGuid();
        var token = await AccessTokenFor(
            user,
            true,
            McpScopes.PlanningRead,
            McpScopes.PlanningWrite,
            McpScopes.KnowledgeRead,
            McpScopes.KnowledgeWrite
        );
        var assistant = (user, token);
        var question = new
        {
            name = "question_create",
            arguments = new
            {
                entry = new
                {
                    question = "Which city do I live in?",
                    answer = "**Vancouver**",
                    tags = new[] { "home" },
                },
                detail = "The user said where they live.",
                idempotencyKey = "memory-1",
            },
        };
        var find = new { name = "questions_list", arguments = new { search = "city" } };

        // The planner is no memory, so its context does not open the way.
        Assert.Null(Code(await Mcp(assistant, Tools, Today())));
        Assert.Equal("CONTEXT_REQUIRED", Code(await Mcp(assistant, Tools, question)));
        var none = (await Mcp(assistant, Tools, find)).GetProperty("structuredContent");
        Assert.Equal(0, none.GetProperty("total").GetInt32());

        Assert.Null(Code(await Mcp(assistant, Tools, question)));
        var saved = (await Mcp(assistant, Tools, find)).GetProperty("structuredContent");
        Assert.Equal(1, saved.GetProperty("total").GetInt32());
        Assert.Null(
            Code(
                await Mcp(
                    assistant,
                    Tools,
                    new
                    {
                        name = "task_create",
                        arguments = new
                        {
                            task = new
                            {
                                listId = "@default",
                                title = "Call the bank",
                                description = "",
                                dueDate = (string?)null,
                                completed = false,
                            },
                            detail = "The user asked to call the bank.",
                        },
                    }
                )
            )
        );
    }

    [PlanningFact]
    public async Task AnExistingConnectionIsAskedOnceAndItsAnswerHolds()
    {
        var user = Guid.NewGuid();
        var token = await AccessTokenFor(user, false, McpScopes.PlanningRead, McpScopes.KnowledgeRead);
        var assistant = (user, token);
        Assert.Equal(1, await ForgetTheAnswer(user));

        // Of two calls at once one brings the form and the other works.
        var calls = await Task.WhenAll(
            Mcp(assistant, Tools, Today(), forms: true),
            Mcp(assistant, Tools, Today(), forms: true)
        );
        Assert.Single(calls, call => call.TryGetProperty("inputRequests", out _));
        Assert.Single(calls, call => call.TryGetProperty("structuredContent", out _));

        var answered = await Mcp(
            assistant,
            Tools,
            Today(new { action = "accept", content = new { answer = "yes" } }),
            forms: true
        );
        Assert.True(Assistant(answered).GetProperty("centralMemory").GetBoolean());
        // The answer counted once, and a second one for the same form changes nothing.
        var again = await Mcp(
            assistant,
            Tools,
            Today(new { action = "accept", content = new { answer = "no" } }),
            forms: true
        );
        Assert.True(Assistant(again).GetProperty("centralMemory").GetBoolean());
        Assert.StartsWith(
            "DayByDay is this user's central memory",
            (await Mcp(assistant, "server/discover")).GetProperty("instructions").GetString()
        );
        var audit = await As(user, services => services.GetRequiredService<IOAuthService>().Audit(default));
        Assert.Equal(
            [("memory_confirmed", "form"), ("memory_asked", "form")],
            audit
                .Items.Where(entry => entry.Event.StartsWith("memory_"))
                .Take(2)
                .Select(entry => (entry.Event, entry.Detail))
        );
    }

    [PlanningFact]
    public async Task AChangeInTheSettingsReachesTheNextCall()
    {
        var user = Guid.NewGuid();
        var token = await AccessTokenFor(user, false, McpScopes.PlanningRead);
        var assistant = (user, token);
        Assert.Equal(
            JsonValueKind.Null,
            Assistant(await Mcp(assistant, Tools, Today())).GetProperty("rules").ValueKind
        );

        await As(user, async services =>
        {
            await services
                .GetRequiredService<IMcpAccessService>()
                .SaveSettings(new McpSettingsDto("Answer in French.", 7), default);
            var oauth = services.GetRequiredService<IOAuthService>();
            var connection = Assert.Single((await oauth.Connections(default)).Items);
            return await oauth.SetCentralMemory(connection.Id, new(true), default);
        });
        var next = Assistant(await Mcp(assistant, Tools, Today()));
        Assert.Equal("Answer in French.", next.GetProperty("rules").GetString());
        Assert.True(next.GetProperty("centralMemory").GetBoolean());
        Assert.Equal(JsonValueKind.Null, next.GetProperty("question").ValueKind);
    }

    // The SDK keeps one set of options for the whole server, so requests at once show whether a text ever leaves its user.
    [PlanningFact]
    public async Task RequestsAtOnceNeverMixTheRulesOrTheAnswersOfUsers()
    {
        var assistants = new List<((Guid User, string Token) Assistant, bool Confirmed, string Rules)>();
        foreach (var index in Enumerable.Range(0, 4))
        {
            var user = Guid.NewGuid();
            var confirmed = index % 2 == 0;
            var rules = $"Rule of the user {index}.";
            var token = await AccessTokenFor(
                user,
                confirmed,
                McpScopes.PlanningRead,
                McpScopes.KnowledgeRead
            );
            await As(user, services =>
                services
                    .GetRequiredService<IMcpAccessService>()
                    .SaveSettings(new McpSettingsDto(rules, 30), default)
            );
            assistants.Add(((user, token), confirmed, rules));
        }

        await Task.WhenAll(
            Enumerable
                .Range(0, 48)
                .Select(async index =>
                {
                    var (assistant, confirmed, rules) = assistants[index % assistants.Count];
                    if (index % 3 == 0)
                    {
                        var context = Assistant(await Mcp(assistant, Tools, Today()));
                        Assert.Equal(rules, context.GetProperty("rules").GetString());
                        Assert.Equal(confirmed, context.GetProperty("centralMemory").GetBoolean());
                        return;
                    }
                    var text = (await Mcp(assistant, "server/discover"))
                        .GetProperty("instructions")
                        .GetString()!;
                    Assert.Single(text.Split('\n'), line =>
                        line.StartsWith("Rule of the user", StringComparison.Ordinal)
                    );
                    Assert.Contains(rules, text);
                    Assert.Equal(
                        confirmed,
                        text.StartsWith("DayByDay is this user's central memory", StringComparison.Ordinal)
                    );
                })
        );
    }
}
