namespace DayByDay.Knowledge.Common.Persistence.Entities;

public sealed class QuestionEntry
{
    public Guid Id { get; init; }
    public required string Question { get; set; }
    public string? Answer { get; set; }
    public required string[] Tags { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
    public DateTimeOffset UpdatedUtc { get; set; }
    public required string Source { get; set; }
}
