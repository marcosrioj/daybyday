namespace DayByDay.Security.Common.Domain;

// The key of each user. It is stored encrypted with the installation key, which is not in the database, so a copy of the
// database opens nothing.
public interface IUserKeys
{
    // Null when the user has no key yet. Then everything they keep is still plain text. With a key everything is
    // encrypted, because the key and the rows always change in one transaction. Throws encryption_unavailable (503) when
    // the installation key is missing or is not the one that encrypted this key.
    Task<UserKey?> Get(Guid userId, CancellationToken ct);
}
