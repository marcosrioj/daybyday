using DayByDay.Common.Infrastructure.ApiErrorHandling;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Knowledge.Business.Question.Persistence;

// Names the operation that takes a write back. The writes of a batch share one, so an undo reverses them together.
public sealed class QuestionOperation(IHttpContextAccessor http)
{
    public Guid? Current { get; private set; }

    // Whether the last create answered a question that was already there. A batch reads it after each item.
    public bool Existing { get; private set; }

    public void Begin() => Current ??= New();

    public Guid Next() => Current ?? New();

    internal void Creating() => Existing = false;

    internal Guid Found(Guid id)
    {
        Existing = true;
        if (http.HttpContext is { } context)
        {
            context.Items[ExistingRecord.Key] = id;
        }
        Answer(ExistingRecord.Header, "true");
        return id;
    }

    private Guid New()
    {
        var id = Guid.NewGuid();
        Answer(Batch.OperationHeader, id.ToString("D"));
        return id;
    }

    private void Answer(string header, string value)
    {
        if (http.HttpContext is { Response.HasStarted: false } context)
        {
            context.Response.Headers[header] = value;
        }
    }
}
