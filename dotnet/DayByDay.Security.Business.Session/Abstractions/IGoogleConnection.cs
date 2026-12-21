using DayByDay.Models.Security.Dtos.Session;

namespace DayByDay.Security.Business.Session.Abstractions;

public interface IGoogleConnection
{
    SessionDto Status(string csrf, bool authenticated);
    string Begin(
        GoogleClientRequestDto client,
        string browser,
        string origin,
        GooglePurpose purpose,
        string? returnTo
    );
    Task<string> Complete(string browser, string origin, string state, string code, CancellationToken ct);
    Task<GoogleCompletion> CompleteSignIn(
        string browser,
        string origin,
        string state,
        string code,
        CancellationToken ct
    );
    bool Disconnect();
}
