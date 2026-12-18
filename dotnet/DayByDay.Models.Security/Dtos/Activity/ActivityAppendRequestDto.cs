namespace DayByDay.Models.Security.Dtos.Activity;

public sealed record ActivityAppendRequestDto(Guid InteractionId, string Detail);
