namespace DayByDay.Models.Security.Dtos.OAuth;

// A pending authorization that the signed-in user is asked to approve.
public sealed record OAuthRequestDto(
    string Id,
    string ClientName,
    string RedirectHost,
    string[] Requested,
    string[] Available,
    DateTimeOffset ExpiresUtc
);
