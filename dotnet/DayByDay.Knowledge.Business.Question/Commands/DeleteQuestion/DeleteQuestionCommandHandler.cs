using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.DeleteQuestion;

internal sealed class DeleteQuestionCommandHandler(KnowledgeDbContext db)
    : IRequestHandler<DeleteQuestionCommand, bool>
{
    public async Task<bool> Handle(DeleteQuestionCommand command, CancellationToken ct)
    {
        await using var transaction = await QuestionWrites.Begin(db, ct);
        var entry = await QuestionWrites.Load(db, command.Id, command.Version, ct);
        var previous = entry.QuestionTags.Select(link => link.TagId).ToArray();
        db.Questions.Remove(entry);
        await QuestionWrites.Save(db, ct);
        await QuestionTags.RemoveUnused(db, previous, ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
