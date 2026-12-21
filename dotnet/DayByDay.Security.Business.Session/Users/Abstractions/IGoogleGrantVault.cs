using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.Users.Abstractions;

// Each member's Google grant, kept encrypted. The owner's grant stays in the private files it always used.
public interface IGoogleGrantVault
{
    Task<GoogleCalendarGrant?> Get(Guid userId, CancellationToken ct);

    // The same read for the synchronous account checks that Gmail makes. It never calls Google.
    GoogleCalendarGrant? Peek(Guid userId);

    Task Save(Guid userId, GoogleCalendarGrant grant, CancellationToken ct);

    Task<bool> Remove(Guid userId, CancellationToken ct);

    // The members who have connected Google, for the sync worker.
    Task<Guid[]> Users(CancellationToken ct);
}
