namespace DayByDay.Security.Common.Persistence.Entities;

// One user's connected account at one provider. The payload holds the grant, encrypted with a key that never enters the
// database, so a database copy or a backup alone does not reveal a refresh token. Subject and email are kept beside it
// so that an account belongs to one user and a mailbox notification finds its user.
public sealed class IntegrationEntry
{
    public Guid UserId { get; init; }
    public required string Provider { get; init; }
    public required string Subject { get; set; }
    public required string Email { get; set; }
    public required byte[] Payload { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
