using DayByDay.Models.Security.Dtos.Session;

namespace DayByDay.Security.Business.Session.Abstractions;

public interface ISessionService
{
    Task<SessionDto> Get(string csrf, DateTimeOffset? expiresUtc, CancellationToken ct);
    Task<string> Begin(
        GoogleConnectRequestDto request,
        string browser,
        string origin,
        GooglePurpose purpose,
        string? returnTo,
        CancellationToken ct
    );
    Task<string> Complete(string browser, string origin, string state, string code, CancellationToken ct);
    Task<bool> Disconnect(CancellationToken ct);

    // The user the last Complete signed in, or null when it did not start a session.
    Guid? SignedInUserId { get; }
}
