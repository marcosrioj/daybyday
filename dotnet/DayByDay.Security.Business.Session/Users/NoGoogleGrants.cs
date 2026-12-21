using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.Users;

// The vault of a host that has no database for members' grants, such as one that serves only the owner's files.
internal sealed class NoGoogleGrants : IGoogleGrantVault
{
    public GoogleCalendarGrant? Peek(Guid userId) => null;

    public Task<GoogleCalendarGrant?> Get(Guid userId, CancellationToken ct) =>
        Task.FromResult<GoogleCalendarGrant?>(null);

    public Task Save(Guid userId, GoogleCalendarGrant grant, CancellationToken ct) =>
        throw new InvalidOperationException("Members' grants need the Security database.");

    public Task<bool> Remove(Guid userId, CancellationToken ct) => Task.FromResult(false);

    public Task<Guid[]> Users(CancellationToken ct) => Task.FromResult<Guid[]>([]);
}
