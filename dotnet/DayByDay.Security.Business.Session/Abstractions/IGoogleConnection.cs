using DayByDay.Models.Security.Dtos.Session;

namespace DayByDay.Security.Business.Session.Abstractions;

public interface IGoogleConnection
{
    // Whether the host has a Google client, and the page's anti-forgery token. Grants are read by the caller.
    SessionDto Status(string csrf, bool authenticated);
    string Begin(
        GoogleConnectRequestDto request,
        string browser,
        string origin,
        GooglePurpose purpose,
        string? returnTo,
        Guid? userId = null
    );
    Task<string> Complete(string browser, string origin, string state, string code, CancellationToken ct);
    Task<GoogleCompletion> CompleteSignIn(
        string browser,
        string origin,
        string state,
        string code,
        CancellationToken ct
    );

    // Ends the consent attempts that are still open, so one begun before a disconnect cannot finish after it.
    void CancelPending();
}
