using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Business.Question.Projections;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using MediatR;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Knowledge.Business.Question.Commands.DeleteQuestion;

internal sealed class DeleteQuestionCommandHandler(
    KnowledgeDbContext db,
    TimeProvider clock,
    QuestionOperation operation,
    IHttpContextAccessor http,
    IChangeLog? log = null
) : IRequestHandler<DeleteQuestionCommand, bool>
{
    public async Task<bool> Handle(DeleteQuestionCommand command, CancellationToken ct)
    {
        await using var transaction = await QuestionWrites.Begin(db, ct);
        var entry = await QuestionWrites.Load(db, command.Id, command.Version, ct);
        var before = QuestionFields.Capture(entry);
        var previous = entry.QuestionTags.Select(link => link.TagId).ToArray();
        QuestionHistory.Record(
            db,
            entry.Id,
            entry.Version + 1,
            "delete",
            operation.Next(),
            http.HttpContext?.Request.Headers.ContainsKey("Authorization") == true ? "mcp" : "web",
            QuestionSnapshot.Of(entry),
            null,
            clock.GetUtcNow()
        );
        db.Questions.Remove(entry);
        await QuestionWrites.Save(db, ct);
        await QuestionTags.RemoveUnused(db, previous, ct);
        await transaction.CommitAsync(ct);
        if (log != null)
        {
            await log.Record("question_delete", $"question={command.Id}", before.ChangesTo(null));
        }
        return true;
    }
}
