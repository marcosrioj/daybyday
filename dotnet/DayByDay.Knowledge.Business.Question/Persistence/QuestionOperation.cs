namespace DayByDay.Knowledge.Business.Question.Persistence;

// Groups the writes of one request, such as a batch, under one operation so an undo reverses them together.
public sealed class QuestionOperation
{
    public Guid? Current { get; private set; }

    public Guid Begin() => Current ??= Guid.NewGuid();

    public Guid Next() => Current ?? Guid.NewGuid();
}
