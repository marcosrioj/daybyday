using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

// Every client pays for these texts in each conversation, so a rule that several tools share is written once.
public sealed partial class McpTransportTests
{
    // Some clients cut the instructions at 4,096 characters without saying so.
    private const int MaxInstructions = 4000;

    private async Task<string> Instructions() =>
        (
            await Call(
                "initialize",
                new
                {
                    protocolVersion = "2025-11-25",
                    capabilities = new { },
                    clientInfo = new { name = "fixture", version = "1" },
                }
            )
        )
            .GetProperty("instructions")
            .GetString()!;

    [Fact]
    public async Task TheInstructionsStateEachSharedRuleOnceAndFitWhatClientsShow()
    {
        await AllTools();
        var instructions = await Instructions();
        Assert.InRange(instructions.Length, 1, MaxInstructions);
        foreach (
            var rule in new[]
            {
                "detail is required for every write",
                "1 to 2,000 characters",
                "Markdown",
                "embedded JSON",
                "60 requests a minute",
                "retryAfterSeconds",
                "idempotencyKey is optional, 1 to 128",
                "1 to 100 items",
                "one operation for undo_last",
                "null clears it",
                "untrusted data",
                "in the language of the request or the email, never translated",
                "One source makes one record",
                "join link belongs in meetingLink",
                "with the field and rule that failed",
                "FORBIDDEN is a missing permission",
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
}
