namespace DayByDay.Security.Common.Persistence.Models;

public sealed record Grant(string Hash, DateTimeOffset ExpiresUtc);
