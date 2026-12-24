using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Business.Question.Projections;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.AspNetCore.Http;

namespace DayByDay.Knowledge.Business.Question.Commands.DeleteQuestion;

internal sealed class DeleteQuestionCommandHandler(
    KnowledgeDbContext db,
    IUserKeys keys,
    TimeProvider clock,
    QuestionOperation operation,
    IHttpContextAccessor http,
    IChangeLog? log = null
) : IRequestHandler<DeleteQuestionCommand, bool>
{
    public async Task<bool> Handle(DeleteQuestionCommand command, CancellationToken ct)
    {
        var key = await keys.Get(db.UserScope, ct);
        await using var transaction = await QuestionWrites.Begin(db, ct);
        var entry = await QuestionWrites.Load(db, command.Id, command.Version, ct);
        var before = QuestionSnapshot.Of(entry, key);
        var previous = entry.QuestionTags.Select(link => link.TagId).ToArray();
        QuestionHistory.Record(
            db,
            key,
            entry.Id,
            entry.Version + 1,
            "delete",
            operation.Next(),
            http.HttpContext?.Request.Headers.ContainsKey("Authorization") == true ? "mcp" : "web",
            before,
            null,
            clock.GetUtcNow()
        );
        db.Questions.Remove(entry);
        await QuestionWrites.Save(db, ct);
        await QuestionTags.RemoveUnused(db, previous, ct);
        await transaction.CommitAsync(ct);
        if (log != null)
        {
            await log.Record(
                "question_delete",
                $"question={command.Id}",
                QuestionFields.Of(before).ChangesTo(null)
            );
        }
        return true;
    }
}
