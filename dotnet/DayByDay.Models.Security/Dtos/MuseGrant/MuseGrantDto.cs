namespace DayByDay.Models.Security.Dtos.MuseGrant;

public sealed class MuseGrantDto
{
    public required bool Enabled
    {
        get; init;
    }
    public DateTimeOffset? ExpiresUtc
    {
        get; init;
    }
}
