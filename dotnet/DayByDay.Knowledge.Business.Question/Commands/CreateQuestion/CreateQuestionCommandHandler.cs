using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;

internal sealed class CreateQuestionCommandHandler(KnowledgeDbContext db, TimeProvider clock)
    : IRequestHandler<CreateQuestionCommand, Guid>
{
    public async Task<Guid> Handle(CreateQuestionCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var now = clock.GetUtcNow();
        var entry = new QuestionEntry
        {
            Id = Guid.NewGuid(),
            Question = QuestionRules.Question(request.Question),
            Answer = QuestionRules.Answer(request.Answer),
            Tags = QuestionRules.Tags(request.Tags),
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            Source = QuestionRules.Source(command.Source),
        };
        db.Questions.Add(entry);
        await db.SaveChangesAsync(ct);
        return entry.Id;
    }
}
