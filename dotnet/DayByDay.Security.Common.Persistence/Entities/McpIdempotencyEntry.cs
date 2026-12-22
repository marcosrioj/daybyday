namespace DayByDay.Security.Common.Persistence.Entities;

// The result of one keyed MCP create, kept for 24 hours so a retry returns it instead of creating a second record.
// Result is null while the first call is still running or ended without a confirmed outcome.
public sealed class McpIdempotencyEntry
{
    public Guid UserId { get; set; }
    public required string Key { get; set; }
    public required string Action { get; set; }
    public required string Hash { get; set; }
    public string? Result { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
}
