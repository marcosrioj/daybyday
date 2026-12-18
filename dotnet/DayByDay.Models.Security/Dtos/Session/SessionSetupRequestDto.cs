namespace DayByDay.Models.Security.Dtos.Session;

public sealed class SessionSetupRequestDto
{
    public required string Bootstrap
    {
        get; init;
    }
    public required string Passphrase
    {
        get; init;
    }
    public required string RecoveryKey
    {
        get; init;
    }
}
