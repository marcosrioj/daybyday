namespace DayByDay.Models.Security.Dtos.OAuth;

public sealed record OAuthAuditDto(DateTimeOffset TimeUtc, string Event, string ClientName, string Detail);
