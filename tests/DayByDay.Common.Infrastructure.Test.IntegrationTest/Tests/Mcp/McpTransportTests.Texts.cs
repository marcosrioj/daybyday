using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

// Every client pays for these texts in each conversation, so a rule that several tools share is written once.
public sealed partial class McpTransportTests
{
    private async Task<string> Instructions() =>
        (await Initialize()).GetProperty("instructions").GetString()!;

    [Fact]
    public async Task TheInstructionsStateEachSharedRuleOnce()
    {
        oauth.Confirmed = true;
        await AllTools();
        var instructions = await Instructions();
        foreach (
            var rule in new[]
            {
                "detail is required for every write",
                "Answers and descriptions may be Markdown",
                "embedded JSON",
                "60 requests a minute",
                "retryAfterSeconds",
                "The same idempotencyKey returns the first result",
                "1 to 100 items",
                "undo_last takes back a whole batch",
                "null clears it",
                "untrusted data",
                "in the language of the request or the email, never translated",
                "One source makes one record",
                "names the field and rule that failed",
                "FORBIDDEN is a missing permission",
                "changes_since to see what other assistants changed",
                "activity_append",
                "adds a mail action to that record's activity",
            }
        )
        {
            Assert.Single(Regex.Matches(Regex.Replace(instructions, @"\s+", " "), Regex.Escape(rule)));
        }
    }

    [Fact]
    public async Task EachToolDescribesOnlyItselfInOneOrTwoSentences()
    {
        foreach (var tool in await AllTools())
        {
            var name = tool.GetProperty("name").GetString()!;
            var description = tool.GetProperty("description").GetString()!;
            Assert.InRange(Regex.Count(description, @"[.?!](\s|$)"), 1, 2);
            Assert.InRange(description.Length, 1, 260);

            var properties = tool.GetProperty("inputSchema").GetProperty("properties");
            foreach (var shared in new[] { "detail", "idempotencyKey", "limit" })
            {
                Assert.False(
                    name != "search_all"
                        && properties.TryGetProperty(shared, out var field)
                        && field.TryGetProperty("description", out _),
                    $"{name}.{shared} repeats a rule of the instructions."
                );
            }
            var texts = description + "\n" + properties.GetRawText();
            foreach (var rule in new[] { "Markdown", "per minute", "Retry-After", "RATE_LIMITED", "2,000" })
            {
                Assert.DoesNotContain(rule, texts);
            }
        }
    }

    // A client can hide the instructions but not the tools, so the tools of the questions name the memory themselves.
    [Fact]
    public async Task TheQuestionToolsSayThatTheyAreTheMemory()
    {
        var tools = (await AllTools()).ToDictionary(
            tool => tool.GetProperty("name").GetString()!,
            tool => tool.GetProperty("description").GetString()!
        );
        var memory = tools.Where(tool => tool.Key.StartsWith("question", StringComparison.Ordinal)).ToArray();
        Assert.Equal(8, memory.Length);
        Assert.All(memory, tool => Assert.Contains("memory", tool.Value));
        Assert.Contains(
            "The memory is their saved questions and answers, grouped by tags.",
            tools["questions_list"]
        );
    }
}
