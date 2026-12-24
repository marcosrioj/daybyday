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

    // The key that encrypts what this user keeps, itself encrypted with the installation key. Null for an account from
    // before encryption that has not created one, whose rows are still plain.
    public byte[]? EncryptionKey { get; set; }

    // When the user last created or changed the key. Null while they use the one that came with their account.
    public DateTimeOffset? KeyChangedUtc { get; set; }
}
