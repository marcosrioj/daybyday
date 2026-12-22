namespace DayByDay.Models.Security.Dtos.Session;

public sealed record LoginRequestDto(string Provider, string? ReturnTo = null);
