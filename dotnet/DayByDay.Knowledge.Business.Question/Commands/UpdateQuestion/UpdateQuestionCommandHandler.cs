using DayByDay.Knowledge.Business.Question.BusinessRules;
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

        var entry = await QuestionWrites.Load(db, command.Id, request.Version, ct);
        entry.Question = question;
        entry.Answer = answer;
        entry.Tags = tags;
        entry.Source = source;
        entry.Version++;
        entry.UpdatedUtc = clock.GetUtcNow();
        return await QuestionWrites.Save(db, ct);
    }
}
