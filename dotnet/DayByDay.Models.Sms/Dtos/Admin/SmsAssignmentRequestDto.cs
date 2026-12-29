namespace DayByDay.Models.Sms.Dtos.Admin;

public sealed record SmsAssignmentRequestDto(Guid UserId, bool Suspended = false);
