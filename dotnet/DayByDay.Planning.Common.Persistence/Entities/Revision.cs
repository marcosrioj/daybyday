namespace DayByDay.Planning.Common.Persistence.Entities;

public sealed class Revision
{
    public Guid Id
    {
        get; init;
    }
    public int Version
    {
        get; init;
    }
    public required byte[] Payload
    {
        get; init;
    }
}
