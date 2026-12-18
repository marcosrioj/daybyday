namespace DayByDay.Models.Security.Dtos.Session;

public sealed class SessionChangeRequestDto
{
    public required string Passphrase
    {
        get; init;
    }
    public required string NewPassphrase
    {
        get; init;
    }
    public required int IdleMinutes
    {
        get; init;
    }
}
