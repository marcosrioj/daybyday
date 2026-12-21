namespace DayByDay.Models.Security.Dtos.OAuth;

public sealed record OAuthConnectionDto(
    Guid Id,
    string ClientName,
    string[] Scopes,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? LastUsedUtc
);
