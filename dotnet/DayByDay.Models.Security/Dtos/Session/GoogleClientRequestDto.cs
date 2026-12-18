namespace DayByDay.Models.Security.Dtos.Session;

public sealed class GoogleClientRequestDto
{
    public string? ClientId { get; init; }
    public string? ClientSecret { get; init; }
}
