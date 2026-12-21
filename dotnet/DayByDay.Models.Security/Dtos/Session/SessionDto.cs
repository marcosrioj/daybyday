namespace DayByDay.Models.Security.Dtos.Session;

public sealed record SessionDto(
    bool Configured,
    bool Connected,
    string Csrf,
    string? Email,
    bool OccurrencesConfigured = false,
    bool OccurrencesConnected = false,
    bool MailConnected = false,
    bool Authenticated = false,
    DateTimeOffset? ExpiresUtc = null,
    string Role = "owner"
);
