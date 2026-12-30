namespace DayByDay.Models.Messages.Dtos.Admin;

public sealed record SmsAssignmentRequestDto(Guid UserId, bool Suspended = false);
