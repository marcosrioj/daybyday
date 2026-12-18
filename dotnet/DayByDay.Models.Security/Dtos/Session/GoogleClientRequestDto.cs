namespace DayByDay.Models.Security.Dtos.Session;

public sealed class GoogleClientRequestDto
{
    public bool TaskOccurrences { get; init; }
    public string? ClientId { get; init; }
    public string? ClientSecret { get; init; }
}
