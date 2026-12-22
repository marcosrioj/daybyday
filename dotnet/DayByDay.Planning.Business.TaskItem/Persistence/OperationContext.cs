using Microsoft.AspNetCore.Http;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Groups the writes of one batch under one operation ID, so a single undo reverses all of them.
// Outside a batch every write is its own operation.
public sealed class OperationContext(IHttpContextAccessor http)
{
    // A create answers only an ID, so the fact that its record was already there travels beside the answer: a batch reads
    // Existing, MCP reads the request's item and the browser reads the response header.
    public const string ExistingKey = "dayByDay.existing";
    public const string ExistingHeader = "DayByDay-Existing";

    public Guid? Current { get; private set; }

    // Whether the last create answered a record that was already there.
    public bool Existing { get; private set; }

    public Guid Next() => Current ?? Guid.NewGuid();

    public IDisposable Begin()
    {
        Current = Guid.NewGuid();
        return new Scope(this);
    }

    internal void Creating() => Existing = false;

    internal string Found(string id)
    {
        Existing = true;
        if (http.HttpContext is { } context)
        {
            context.Items[ExistingKey] = id;
            if (!context.Response.HasStarted)
            {
                context.Response.Headers[ExistingHeader] = "true";
            }
        }
        return id;
    }

    private sealed class Scope(OperationContext owner) : IDisposable
    {
        public void Dispose() => owner.Current = null;
    }
}
