namespace DayByDay.Planning.Common.Persistence.Entities;

public sealed class Change
{
    public Guid Id
    {
        get; init;
    }
    public Guid? ItemId
    {
        get; init;
    }
}
