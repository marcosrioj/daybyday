namespace DayByDay.Models.Security.Dtos.OAuth;

// A pending authorization the owner is asked to approve.
public sealed record OAuthRequestDto(
    string Id,
    string ClientName,
    string RedirectHost,
    string[] Requested,
    string[] Available,
    DateTimeOffset ExpiresUtc
);
