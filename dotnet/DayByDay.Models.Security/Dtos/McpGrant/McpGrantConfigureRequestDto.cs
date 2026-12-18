using System.Text.Json.Serialization;

namespace DayByDay.Models.Security.Dtos.McpGrant;

public sealed class McpGrantConfigureRequestDto
{
    public required string Passphrase
    {
        get; init;
    }
    public required bool Enabled
    {
        get; init;
    }
    public Guid? ExpectedKeyId
    {
        get; init;
    }
    public required string[] Scopes
    {
        get; init;
    }
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public required int ExpiresInDays
    {
        get; init;
    }
}
