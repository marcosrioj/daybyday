namespace DayByDay.Models.Security.Dtos.OAuth;

// The form fields of a token request for the authorization code and refresh token grants.
public sealed record OAuthTokenRequestDto(
    string? GrantType,
    string? Code,
    string? RedirectUri,
    string? ClientId,
    string? CodeVerifier,
    string? RefreshToken,
    string? Resource,
    string? Scope
);
