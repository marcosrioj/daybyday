namespace DayByDay.Models.Security.Dtos.McpGrant;

public sealed class McpGrantDto
{
    public required bool Enabled
    {
        get; init;
    }
    public string? RemoteEndpoint
    {
        get; init;
    }
    public Guid? KeyId
    {
        get; init;
    }
    public required string[] Scopes
    {
        get; init;
    }
    public DateTimeOffset? CreatedUtc
    {
        get; init;
    }
    public DateTimeOffset? ExpiresUtc
    {
        get; init;
    }
}
