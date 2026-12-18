namespace DayByDay.Models.Security.Dtos.MuseGrant;

public sealed class MuseGrantConfigureRequestDto
{
    public required string Passphrase
    {
        get; init;
    }
    public required bool Enabled
    {
        get; init;
    }
}
