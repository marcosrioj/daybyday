namespace DayByDay.Planning.Common.Persistence.Entities;

public sealed class Item
{
    public Guid Id
    {
        get; init;
    }
    public int Version
    {
        get; set;
    }
    public required byte[] Payload
    {
        get; set;
    }
    public DateTimeOffset CreatedUtc
    {
        get; init;
    }
}
