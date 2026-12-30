namespace DayByDay.Models.Messages.Dtos.Admin;

// The user who has a number.
public sealed record SmsAssignmentDto(Guid UserId, string Email, DateTimeOffset CreatedUtc, bool Suspended);
