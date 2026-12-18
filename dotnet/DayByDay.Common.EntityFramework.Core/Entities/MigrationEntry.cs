namespace DayByDay.Common.EntityFramework.Core.Entities;

public sealed class MigrationEntry
{
    public required string MigrationId
    {
        get; init;
    }
    public required string ProductVersion
    {
        get; init;
    }
}
