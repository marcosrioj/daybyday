namespace DayByDay.Models.Security.Dtos.McpAccess;

public sealed record McpAccessRequestDto(string[] Scopes, string? ExpectedKeyId);
