using DayByDay.Common.Infrastructure.ApiErrorHandling;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Names the operation that takes a write back. The writes of a batch share one, so a single undo reverses all of them.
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

    public Guid Next() => Current ?? New();

    public IDisposable Begin()
    {
        Current = New();
        return new Scope(this);
    }

    private Guid New()
    {
        var id = Guid.NewGuid();
        Answer(Batch.OperationHeader, id.ToString("D"));
        return id;
    }

    internal void Creating() => Existing = false;

    internal string Found(string id)
    {
        Existing = true;
        if (http.HttpContext is { } context)
        {
            context.Items[ExistingKey] = id;
        }
        Answer(ExistingHeader, "true");
        return id;
    }

    private void Answer(string header, string value)
    {
        if (http.HttpContext is { Response.HasStarted: false } context)
        {
            context.Response.Headers[header] = value;
        }
    }

    private sealed class Scope(OperationContext owner) : IDisposable
    {
        public void Dispose() => owner.Current = null;
    }
}
