namespace DayByDay.Models.Security.Dtos.OAuth;

// The client metadata a dynamic registration request may carry (RFC 7591). Unknown fields are ignored.
public sealed record OAuthRegistrationDto(
    string? ClientName,
    string[]? RedirectUris,
    string? TokenEndpointAuthMethod,
    string[]? GrantTypes,
    string[]? ResponseTypes
);
