namespace DayByDay.Security.Common.Persistence.Entities;

public sealed class Owner
{
    public bool Singleton { get; set; } = true;
    public required byte[] Envelope
    {
        get; set;
    }
}
