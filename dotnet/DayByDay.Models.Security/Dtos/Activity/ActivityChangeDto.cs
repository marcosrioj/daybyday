namespace DayByDay.Models.Security.Dtos.Activity;

public sealed record ActivityChangeDto(string Field, string? Before, string? After);
