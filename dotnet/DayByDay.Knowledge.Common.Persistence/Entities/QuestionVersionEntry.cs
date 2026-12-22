namespace DayByDay.Knowledge.Common.Persistence.Entities;

// One step in the history of a question: the state before and after a create, edit or delete.
// A batch shares one OperationId, so an undo reverses it as a whole.
public sealed class QuestionVersionEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; set; }
    public Guid QuestionId { get; init; }
    public int RecordVersion { get; init; }
    public required string Operation { get; init; }
    public Guid OperationId { get; init; }
    public required string Source { get; init; }

    // The assistant's name when it made the change. It is a copy, so it stays after the assistant is disconnected.
    public string? Agent { get; init; }
    public string? BeforeJson { get; init; }
    public string? AfterJson { get; init; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset? UndoneUtc { get; set; }
}
