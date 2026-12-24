namespace DayByDay.Models.Security.Dtos.Encryption;

// Whether the user's questions, answers and activity are encrypted with a key of their own. ChangedUtc is when the user
// last created or changed that key, and null while they use the one that came with the account. NextChangeUtc is when
// they may change it again, and null when they may do it now. Available is false when this installation runs with another
// installation key than the one that protects the user's key, so nothing of theirs opens until the right one is back.
public sealed record EncryptionDto(
    bool Encrypted,
    DateTimeOffset? ChangedUtc = null,
    DateTimeOffset? NextChangeUtc = null,
    bool Available = true
);
