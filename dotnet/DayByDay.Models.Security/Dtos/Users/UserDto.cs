namespace DayByDay.Models.Security.Dtos.Users;

public sealed record UserDto(
    Guid Id,
    string Email,
    string Role,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? LastSeenUtc,
    DateTimeOffset? DisabledUtc
);
