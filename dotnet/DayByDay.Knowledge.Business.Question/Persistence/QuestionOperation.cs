using DayByDay.Common.Infrastructure.ApiErrorHandling;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Knowledge.Business.Question.Persistence;

// Groups the writes of one request, such as a batch, under one operation so an undo reverses them together.
public sealed class QuestionOperation(IHttpContextAccessor http)
{
    public Guid? Current { get; private set; }

    public void Begin()
    {
        var id = Current ??= Guid.NewGuid();
        if (http.HttpContext is { Response.HasStarted: false } context)
        {
            context.Response.Headers[Batch.OperationHeader] = id.ToString("D");
        }
    }

    public Guid Next() => Current ?? Guid.NewGuid();
}
