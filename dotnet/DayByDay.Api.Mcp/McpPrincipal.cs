namespace DayByDay.Api.Mcp;

// The request context of an MCP call. Method is static_key or oauth. ClientId is set for OAuth only.
public sealed record McpPrincipal(Guid UserId, string Method, string? ClientId, string[] Scopes);
