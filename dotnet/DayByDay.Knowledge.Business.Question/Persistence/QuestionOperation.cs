using DayByDay.Common.Infrastructure.ApiErrorHandling;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Knowledge.Business.Question.Persistence;

// Names the operation that takes a write back. The writes of a batch share one, so an undo reverses them together.
public sealed class QuestionOperation(IHttpContextAccessor http)
{
    public Guid? Current { get; private set; }

    public void Begin() => Current ??= New();

    public Guid Next() => Current ?? New();

    private Guid New()
    {
        var id = Guid.NewGuid();
        if (http.HttpContext is { Response.HasStarted: false } context)
        {
            context.Response.Headers[Batch.OperationHeader] = id.ToString("D");
        }
        return id;
    }
}
