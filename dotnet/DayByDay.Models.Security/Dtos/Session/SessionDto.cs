namespace DayByDay.Models.Security.Dtos.Session;

public sealed class SessionDto
{
    public required string Csrf
    {
        get; init;
    }
    public required bool Initialized
    {
        get; init;
    }
    public required bool Unlocked
    {
        get; init;
    }
    public required int IdleMinutes
    {
        get; init;
    }
}
