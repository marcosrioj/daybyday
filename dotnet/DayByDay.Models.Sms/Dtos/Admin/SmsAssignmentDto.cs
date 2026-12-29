namespace DayByDay.Models.Sms.Dtos.Admin;

// The user who has a number.
public sealed record SmsAssignmentDto(Guid UserId, string Email, DateTimeOffset CreatedUtc, bool Suspended);
