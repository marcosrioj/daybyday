namespace DayByDay.Models.Security.Dtos.OAuth;

// CentralMemory is the user's answer about this assistant, or null while they have not answered.
// CentralMemoryAskedUtc is when they were last asked or last answered.
public sealed record OAuthConnectionDto(
    Guid Id,
    string ClientName,
    string[] Scopes,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? LastUsedUtc,
    bool? CentralMemory,
    DateTimeOffset? CentralMemoryAskedUtc
);
