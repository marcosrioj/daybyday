namespace DayByDay.Security.Common.Persistence.Entities;

// A person who can sign in. The owner is the user with the fixed owner ID. Everyone else is a member.
public sealed class UserEntry
{
    public Guid Id { get; set; }
    public required string GoogleSubject { get; set; }
    public required string Email { get; set; }
    public required string Role { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? LastSeenUtc { get; set; }
    public DateTimeOffset? DisabledUtc { get; set; }
}
