using DayByDay.Models.Security.Dtos.OAuth;

namespace DayByDay.Security.Business.Session.OAuth.Abstractions;

public interface IOAuthService
{
    Task<string> Metadata(string kind, Guid? address, CancellationToken ct);
    Task<string> Register(OAuthRegistrationDto request, CancellationToken ct);
    Task<string> Authorize(OAuthAuthorizeRequestDto request, CancellationToken ct);
    Task<OAuthRequestDto> Request(string id, CancellationToken ct);
    Task<string> Decide(string id, OAuthDecisionDto decision, CancellationToken ct);
    Task<string> Token(OAuthTokenRequestDto request, CancellationToken ct);
    Task<bool> Revoke(string token, CancellationToken ct);
    Task<OAuthPrincipalDto?> Authenticate(string token, Guid? address, CancellationToken ct);
    Task<OAuthConnectionPageDto> Connections(CancellationToken ct);
    Task<bool> Disconnect(Guid id, CancellationToken ct);
    Task<OAuthAuditPageDto> Audit(CancellationToken ct);
}
