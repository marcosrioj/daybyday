namespace DayByDay.Security.Common.Persistence.Entities;

// A person who can sign in. Role is admin or user. How they sign in is in UserIdentityEntry.
public sealed class User
{
    public Guid Id { get; set; }
    public required string Email { get; set; }
    public required string Role { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? LastSeenUtc { get; set; }
    public DateTimeOffset? DisabledUtc { get; set; }
}
