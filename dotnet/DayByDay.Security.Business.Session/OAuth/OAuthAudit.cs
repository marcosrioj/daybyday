using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;

namespace DayByDay.Security.Business.Session.OAuth;

internal static class OAuthAudit
{
    // The detail is a short fixed code. Nothing the client sent is copied into it.
    public static void Add(
        SecurityDbContext db,
        DateTimeOffset now,
        string name,
        string? clientId,
        Guid? grantId,
        Guid? userId,
        string detail = ""
    ) =>
        db.OAuthAudit.Add(
            new OAuthAuditEntry
            {
                Id = Guid.NewGuid(),
                TimeUtc = now,
                Event = name,
                ClientId = clientId,
                GrantId = grantId,
                UserId = userId,
                Detail = detail,
            }
        );
}
