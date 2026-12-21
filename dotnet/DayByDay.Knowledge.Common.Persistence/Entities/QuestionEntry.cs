namespace DayByDay.Knowledge.Common.Persistence.Entities;

public sealed class QuestionEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; set; }
    public required string Question { get; set; }
    public string? Answer { get; set; }
    public ICollection<QuestionTag> QuestionTags { get; init; } = [];
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
    public required string Source { get; set; }
}
