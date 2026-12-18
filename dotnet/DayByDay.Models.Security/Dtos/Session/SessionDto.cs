namespace DayByDay.Models.Security.Dtos.Session;

public sealed record SessionDto(bool Configured, bool Connected, string Csrf, string? Email);
