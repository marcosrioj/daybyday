using DayByDay.Models.Security.Dtos.OAuth;

namespace DayByDay.Security.Business.Session.OAuth.Abstractions;

public interface IOAuthService
{
    Task<string> Metadata(Guid? address, CancellationToken ct);
    Task<string> Register(OAuthRegistrationDto request, CancellationToken ct);
    Task<string> Authorize(OAuthAuthorizeRequestDto request, CancellationToken ct);
    Task<OAuthRequestDto> Request(string id, CancellationToken ct);
    Task<string> Decide(string id, OAuthDecisionDto decision, CancellationToken ct);
    Task<string> Token(OAuthTokenRequestDto request, CancellationToken ct);
    Task<bool> Revoke(string token, CancellationToken ct);
    Task<OAuthPrincipalDto?> Authenticate(string token, Guid address, CancellationToken ct);
    Task<OAuthConnectionPageDto> Connections(CancellationToken ct);
    Task<bool> Disconnect(Guid id, CancellationToken ct);
    Task<OAuthAuditPageDto> Audit(CancellationToken ct);

    // The person's answer in Settings about one connected assistant.
    Task<bool> SetCentralMemory(Guid id, CentralMemoryRequestDto request, CancellationToken ct);

    // The question to put to the user, which is then marked as asked, or null when it is not time to ask.
    Task<string?> AskCentralMemory(Guid id, bool form, CancellationToken ct);

    // The answer from a form that the assistant showed. False when none was waiting for one.
    Task<bool> AnswerCentralMemory(Guid id, bool confirmed, CancellationToken ct);
}
