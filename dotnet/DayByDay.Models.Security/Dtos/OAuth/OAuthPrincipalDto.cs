namespace DayByDay.Models.Security.Dtos.OAuth;

// Who an access token acts for: the user, the client that holds it, the client's name and what it may do.
public sealed record OAuthPrincipalDto(
    Guid UserId,
    Guid GrantId,
    string ClientId,
    string ClientName,
    string[] Scopes
);
