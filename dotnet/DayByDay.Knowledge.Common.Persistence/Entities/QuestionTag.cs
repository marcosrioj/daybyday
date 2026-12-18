namespace DayByDay.Knowledge.Common.Persistence.Entities;

public sealed class QuestionTag
{
    public Guid QuestionId { get; init; }
    public Guid TagId { get; init; }
    public int Position { get; init; }
    public QuestionEntry Question { get; init; } = null!;
    public Tag Tag { get; init; } = null!;
}
