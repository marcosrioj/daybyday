using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Integrations;

namespace DayByDay.Security.Business.Session.Abstractions;

public interface ISessionService
{
    // ExpiresUtc is set when the browser has a session.
    Task<SessionDto> Get(string csrf, DateTimeOffset? expiresUtc, CancellationToken ct);

    // Returns the provider's sign-in page.
    Task<string> SignIn(LoginRequestDto login, string browser, string origin, CancellationToken ct);

    // Finishes signing in or connecting an account when the provider sends the browser back.
    Task<ConsentResult> Complete(
        string provider,
        string browser,
        string origin,
        string state,
        string code,
        CancellationToken ct
    );
}
