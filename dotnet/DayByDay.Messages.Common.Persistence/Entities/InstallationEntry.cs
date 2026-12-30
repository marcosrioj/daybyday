namespace DayByDay.Messages.Common.Persistence.Entities;

// One row that says which installation this data belongs to. A database that was restored into another installation does
// not match, and then nothing is sent until an admin releases it.
public sealed class InstallationEntry
{
    public const int Only = 1;

    public int Id { get; init; }
    public required string Identity { get; set; }
    public DateTimeOffset? HeldUtc { get; set; }

    // Messages that arrived at the provider before this were compared with the ones received here.
    public DateTimeOffset InboundCheckedUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
