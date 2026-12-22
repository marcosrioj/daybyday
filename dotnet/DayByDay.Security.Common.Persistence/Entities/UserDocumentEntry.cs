namespace DayByDay.Security.Common.Persistence.Entities;

// One small private document of one user, such as the Gmail cursor or the owner's MCP key hash. It replaces the private
// files the application used to keep on the host's disk.
public sealed class UserDocumentEntry
{
    public Guid UserId { get; set; }
    public required string Name { get; set; }
    public required string Content { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
