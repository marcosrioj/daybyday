namespace DayByDay.Planning.Common.Persistence.Entities;

// A checklist item inside a task. The natural key lets a batch upsert find an item again without an ID.
public sealed class TaskItemEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid TaskId { get; init; }
    public string? NaturalKey { get; set; }
    public required string Text { get; set; }
    public bool Checked { get; set; }
    public DateTimeOffset? CheckedUtc { get; set; }
    public int Position { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
