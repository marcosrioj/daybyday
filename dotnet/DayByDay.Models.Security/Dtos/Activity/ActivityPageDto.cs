namespace DayByDay.Models.Security.Dtos.Activity;

public sealed record ActivityPageDto(ActivityDto[] Items, bool HasMore, int Total);
