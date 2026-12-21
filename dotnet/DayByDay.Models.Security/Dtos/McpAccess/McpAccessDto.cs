namespace DayByDay.Models.Security.Dtos.McpAccess;

public sealed record McpAccessDto(
    bool Enabled,
    string[] Scopes,
    string? RemoteEndpoint,
    string? KeyId,
    bool StaticKeyEnabled,
    bool OAuthEnabled
);
