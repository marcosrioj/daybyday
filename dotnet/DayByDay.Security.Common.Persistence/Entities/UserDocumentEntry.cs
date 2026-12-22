namespace DayByDay.Security.Common.Persistence.Entities;

// One small private document of one user, such as the mail cursor.
public sealed class UserDocumentEntry
{
    public Guid UserId { get; set; }
    public required string Name { get; set; }
    public required string Content { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
