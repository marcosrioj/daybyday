using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace DayByDay.Api.Mcp;

// The reply kept for an idempotency key: its text blocks and its structured content.
internal static class Stored
{
    private sealed record Reply(string[] Text, JsonElement? Structured);

    public static string Write(CallToolResult response) =>
        JsonSerializer.Serialize(
            new Reply(
                [.. response.Content.OfType<TextContentBlock>().Select(block => block.Text)],
                response.StructuredContent
            )
        );

    public static CallToolResult Read(string value)
    {
        var reply = JsonSerializer.Deserialize<Reply>(value)!;
        return new()
        {
            Content = [.. reply.Text.Select(text => (ContentBlock)new TextContentBlock { Text = text })],
            StructuredContent = reply.Structured,
        };
    }
}
