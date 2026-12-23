namespace DayByDay.Models.Security.Dtos.OAuth;

// Who an access token acts for: the user, the client that holds it, the client's name, what it may do and
// whether the user confirmed DayByDay as their central memory for it.
public sealed record OAuthPrincipalDto(
    Guid UserId,
    Guid GrantId,
    string ClientId,
    string ClientName,
    string[] Scopes,
    bool? CentralMemory
);
