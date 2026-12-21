namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Groups the writes of one batch under one operation ID, so a single undo reverses all of them.
// Outside a batch every write is its own operation.
public sealed class OperationContext
{
    public Guid? Current { get; private set; }

    public Guid Next() => Current ?? Guid.NewGuid();

    public IDisposable Begin()
    {
        Current = Guid.NewGuid();
        return new Scope(this);
    }

    private sealed class Scope(OperationContext owner) : IDisposable
    {
        public void Dispose() => owner.Current = null;
    }
}
