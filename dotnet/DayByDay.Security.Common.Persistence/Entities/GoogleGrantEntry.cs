namespace DayByDay.Security.Common.Persistence.Entities;

// One user's Google grant, the owner's included. The payload is encrypted with a key that never enters the database,
// so a database copy or a backup alone does not reveal a refresh token.
public sealed class GoogleGrantEntry
{
    public Guid UserId { get; set; }
    public required byte[] Payload { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
