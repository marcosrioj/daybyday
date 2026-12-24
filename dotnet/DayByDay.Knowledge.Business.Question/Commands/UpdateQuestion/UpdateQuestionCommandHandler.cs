using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Business.Question.Projections;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.UpdateQuestion;

internal sealed class UpdateQuestionCommandHandler(
    KnowledgeDbContext db,
    IUserKeys keys,
    TimeProvider clock,
    QuestionOperation operation,
    IChangeLog? log = null
) : IRequestHandler<UpdateQuestionCommand, bool>
{
    public async Task<bool> Handle(UpdateQuestionCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var question = QuestionRules.Question(request.Question);
        var answer = QuestionRules.Answer(request.Answer);
        var tags = QuestionRules.Tags(request.Tags);
        var source = QuestionRules.Source(command.Source);
        var key = await keys.Get(db.UserScope, ct);

        await using var transaction = await QuestionWrites.Begin(db, ct);
        var entry = await QuestionWrites.Load(db, command.Id, request.Version, ct);
        var before = QuestionSnapshot.Of(entry, key);
        entry.Question = question;
        entry.Answer = answer;
        key.Seal(entry);
        entry.Source = source;
        entry.Agent = db.Agent;
        entry.Version++;
        entry.UpdatedUtc = clock.GetUtcNow();
        QuestionHistory.Record(
            db,
            key,
            entry.Id,
            entry.Version,
            "update",
            operation.Next(),
            source,
            before,
            new(question, answer, tags, entry.CreatedUtc, source),
            entry.UpdatedUtc
        );
        if (!before.Tags.SequenceEqual(tags))
        {
            // Release old positions before reordering. Both saves are in the same transaction.
            var previous = entry.QuestionTags.Select(link => link.TagId).ToArray();
            entry.QuestionTags.Clear();
            await QuestionWrites.Save(db, ct);
            await QuestionTags.Assign(db, entry, tags, ct);
            await QuestionWrites.Save(db, ct);
            await QuestionTags.RemoveUnused(db, previous, ct);
        }
        else
        {
            await QuestionWrites.Save(db, ct);
        }
        await transaction.CommitAsync(ct);
        if (log != null)
        {
            await log.Record(
                "question_update",
                $"question={command.Id}",
                QuestionFields.Of(before).ChangesTo(new(question, answer, tags))
            );
        }
        return true;
    }
}
