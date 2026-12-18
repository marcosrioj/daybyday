namespace DayByDay.Knowledge.Common.Persistence.Entities;

public sealed class Tag
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public ICollection<QuestionTag> QuestionTags { get; init; } = [];
}
