using System.Text.Json;
using DayByDay.Models.Security.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

public sealed partial class McpTransportTests
{
    private static readonly string[] OverviewTools = ["changes_since", "search_all", "today_context"];

    private async Task SaveQuestion()
    {
        Configure(McpScopes.KnowledgeWrite);
        await Tool(
            "question_create",
            new
            {
                entry = new
                {
                    question = "Which vendor?",
                    answer = (string?)null,
                    tags = Array.Empty<string>(),
                },
                detail = "Save.",
            }
        );
    }

    private async Task<string[]> Discovered(params string[] scopes)
    {
        Configure(scopes);
        return (await Call("tools/list", new { }))
            .GetProperty("tools")
            .EnumerateArray()
            .Select(tool => tool.GetProperty("name").GetString()!)
            .ToArray();
    }

    [Fact]
    public async Task OverviewToolsAppearForAnyReadScopeThatTheyCover()
    {
        foreach (var scope in new[] { McpScopes.PlanningRead, McpScopes.KnowledgeRead, McpScopes.MailRead })
        {
            Assert.Subset((await Discovered(scope)).ToHashSet(), OverviewTools.ToHashSet());
        }
        // Activity alone offers only the change feed. Writes and sending alone offer none of them.
        var activityOnly = await Discovered(McpScopes.ActivityRead);
        Assert.Contains("changes_since", activityOnly);
        Assert.DoesNotContain("today_context", activityOnly);
        Assert.DoesNotContain("search_all", activityOnly);
        foreach (
            var scope in new[]
            {
                McpScopes.PlanningWrite,
                McpScopes.KnowledgeWrite,
                McpScopes.MailSend,
                McpScopes.ActivityWrite,
            }
        )
        {
            Assert.Empty((await Discovered(scope)).Intersect(OverviewTools));
        }
    }

    [Fact]
    public async Task TodayContextReturnsOnlyTheSectionsTheKeyMayRead()
    {
        Configure(McpScopes.PlanningRead);
        var raw = await Tool("today_context", new { zone = "UTC" });
        Assert.True(raw.TryGetProperty("structuredContent", out var planning), raw.ToString());
        Assert.Empty(planning.GetProperty("todayTasks").EnumerateArray());
        Assert.Equal(
            ["questions", "mail"],
            planning.GetProperty("skipped").EnumerateArray().Select(item => item.GetString())
        );
        Assert.Equal(JsonValueKind.Null, planning.GetProperty("questions").ValueKind);
        Assert.Equal("succeeded", activity.Last.Status);
        Assert.Equal("today_context", activity.Last.Action);
        Assert.Equal("zone=UTC", activity.Last.Target);
        Assert.Empty(mail.Calls);

        await SaveQuestion();
        Configure(McpScopes.PlanningRead, McpScopes.KnowledgeRead, McpScopes.MailRead);
        var rawAll = await Tool("today_context", new { zone = "UTC", date = "2026-12-21" });
        Assert.True(rawAll.TryGetProperty("structuredContent", out var all), rawAll.ToString());
        Assert.Equal("2026-12-21", all.GetProperty("date").GetString());
        Assert.Empty(all.GetProperty("skipped").EnumerateArray());
        Assert.Equal(1, all.GetProperty("questions").GetProperty("total").GetInt32());
        Assert.Equal(2, all.GetProperty("mail").GetProperty("unreadRecent").GetInt32());
    }

    [Fact]
    public async Task ChangesSinceHandsOutACursorThatExpiresAfterSevenDays()
    {
        Configure(McpScopes.PlanningRead);
        var start = (await Tool("changes_since", new { })).GetProperty("structuredContent");
        Assert.True(start.GetProperty("initial").GetBoolean());
        var cursor = start.GetProperty("cursor").GetString();

        clock.Advance(TimeSpan.FromDays(6));
        var next = (await Tool("changes_since", new { cursor })).GetProperty("structuredContent");
        Assert.False(next.GetProperty("initial").GetBoolean());
        Assert.Empty(next.GetProperty("changes").EnumerateArray());
        Assert.Equal(
            ["questions", "mail", "activity"],
            next.GetProperty("skipped").EnumerateArray().Select(item => item.GetString())
        );

        clock.Advance(TimeSpan.FromDays(2));
        var expired = await Failed("changes_since", new { cursor });
        Assert.Equal("CURSOR_EXPIRED", expired.Code);
        var invalid = await Failed("changes_since", new { cursor = "nonsense" });
        Assert.Equal("CURSOR_EXPIRED", invalid.Code);
    }

    [Fact]
    public async Task SearchAllChecksItsArgumentsAndNamesTheAreasItSkipped()
    {
        await SaveQuestion();
        Configure(McpScopes.KnowledgeRead);
        var found = (
            await Tool("search_all", new { query = "vendor", types = new[] { "questions", "tasks" } })
        ).GetProperty("structuredContent");
        Assert.Equal(
            ["tasks"],
            found.GetProperty("skipped").EnumerateArray().Select(item => item.GetString())
        );
        Assert.Single(found.GetProperty("questions").EnumerateArray());

        var unknown = await Failed("search_all", new { query = "x", types = new[] { "notes" } });
        Assert.Equal("VALIDATION_ERROR", unknown.Code);
        Assert.Equal("types", unknown.Body.GetProperty("details").GetProperty("field").GetString());

        var rejected = await Call(
            "tools/call",
            new { name = "search_all", arguments = new { query = "x", extra = 1 } },
            422
        );
        Assert.Equal("invalid_arguments", rejected.GetProperty("errorCode").GetString());
        var scoped = await Call(
            "tools/call",
            new { name = "today_context", arguments = new { zone = "UTC" } },
            200
        );
        Assert.False(scoped.TryGetProperty("isError", out _));
    }
}
