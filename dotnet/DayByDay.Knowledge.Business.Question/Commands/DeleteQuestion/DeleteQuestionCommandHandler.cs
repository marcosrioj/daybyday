using DayByDay.Knowledge.Common.Persistence.DbContext;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.DeleteQuestion;

internal sealed class DeleteQuestionCommandHandler(KnowledgeDbContext db)
    : IRequestHandler<DeleteQuestionCommand, bool>
{
    public async Task<bool> Handle(DeleteQuestionCommand command, CancellationToken ct)
    {
        var entry = await QuestionWrites.Load(db, command.Id, command.Version, ct);
        db.Questions.Remove(entry);
        return await QuestionWrites.Save(db, ct);
    }
}
