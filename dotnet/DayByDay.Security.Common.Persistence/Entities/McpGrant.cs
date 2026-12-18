namespace DayByDay.Security.Common.Persistence.Entities;

public sealed class McpGrant
{
    public bool Singleton { get; set; } = true;
    public required byte[] GrantData
    {
        get; set;
    }
}
