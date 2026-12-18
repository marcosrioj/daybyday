using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.UpdateQuestion;

internal sealed class UpdateQuestionCommandHandler(KnowledgeDbContext db, TimeProvider clock)
    : IRequestHandler<UpdateQuestionCommand, bool>
{
    public async Task<bool> Handle(UpdateQuestionCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var question = QuestionRules.Question(request.Question);
        var answer = QuestionRules.Answer(request.Answer);
        var tags = QuestionRules.Tags(request.Tags);
        var source = QuestionRules.Source(command.Source);

        await using var transaction = await QuestionWrites.Begin(db, ct);
        var entry = await QuestionWrites.Load(db, command.Id, request.Version, ct);
        entry.Question = question;
        entry.Answer = answer;
        entry.Source = source;
        entry.Version++;
        entry.UpdatedUtc = clock.GetUtcNow();
        var current = entry.QuestionTags.OrderBy(link => link.Position).Select(link => link.Tag.Name);
        if (!current.SequenceEqual(tags))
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
        return true;
    }
}
