namespace DayByDay.Security.Common.Persistence.Models;

public sealed record Grant(
    Guid KeyId,
    string Hash,
    string[] Scopes,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? ExpiresUtc
)
{
    public bool IsActive(DateTimeOffset nowUtc) =>
        CreatedUtc <= nowUtc && (ExpiresUtc == null || nowUtc < ExpiresUtc);
}
