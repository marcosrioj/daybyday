namespace DayByDay.Models.Security.Dtos.McpAccess;

// The signed-in user's own MCP address and whether assistants may connect. Without an MCP hostname the address is the
// local one, which only a program on this computer can reach.
public sealed record McpAccessDto(string Address, bool OAuthEnabled);
