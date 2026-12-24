namespace DayByDay.Knowledge.Common.Persistence.Entities;

public sealed class QuestionEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; set; }
    public required string Question { get; set; }
    public string? Answer { get; set; }

    // Finds a question that is already there without reading any, see QuestionCipher. Null while the user has no key.
    public string? Digest { get; set; }
    public ICollection<QuestionTag> QuestionTags { get; init; } = [];
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
    public required string Source { get; set; }

    // The assistant's name when it made the change. It is a copy, so it stays after the assistant is disconnected.
    public string? Agent { get; set; }
}
