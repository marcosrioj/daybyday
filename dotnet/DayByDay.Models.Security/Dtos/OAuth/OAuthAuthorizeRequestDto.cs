namespace DayByDay.Models.Security.Dtos.OAuth;

// The query of an authorization request, as the client sent it.
public sealed record OAuthAuthorizeRequestDto(
    string? ClientId,
    string? RedirectUri,
    string? ResponseType,
    string? Scope,
    string? State,
    string? CodeChallenge,
    string? CodeChallengeMethod,
    string? Resource
);
