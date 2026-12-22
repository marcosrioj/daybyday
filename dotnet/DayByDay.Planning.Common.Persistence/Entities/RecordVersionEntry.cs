namespace DayByDay.Planning.Common.Persistence.Entities;

// One step in a record's history. BeforeJson is null for a creation. AfterJson holds the stored state, including a
// deletion marker. An undo restores BeforeJson. OperationId groups the steps of one batch.
public sealed class RecordVersionEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; set; }
    public required string Kind { get; init; }
    public Guid RecordId { get; init; }
    public int RecordVersion { get; init; }
    public required string Operation { get; init; }
    public Guid OperationId { get; init; }
    public required string Source { get; init; }

    // The assistant's name when it made the change. It is a copy, so it stays after the assistant is disconnected.
    public string? Agent { get; init; }
    public string? BeforeJson { get; init; }
    public required string AfterJson { get; init; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset? UndoneUtc { get; set; }
}
