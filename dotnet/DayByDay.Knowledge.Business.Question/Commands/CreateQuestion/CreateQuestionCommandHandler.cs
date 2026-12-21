using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;

internal sealed class CreateQuestionCommandHandler(
    KnowledgeDbContext db,
    TimeProvider clock,
    QuestionOperation operation,
    IChangeLog log
) : IRequestHandler<CreateQuestionCommand, Guid>
{
    public async Task<Guid> Handle(CreateQuestionCommand command, CancellationToken ct)
    {
        var entry = NewEntry(command, clock.GetUtcNow(), db.UserScope);
        var tags = QuestionRules.Tags(command.Request.Tags);

        await using var transaction = await QuestionWrites.Begin(db, ct);
        await QuestionTags.Assign(db, entry, tags, ct);
        db.Questions.Add(entry);
        QuestionHistory.Record(
            db,
            entry.Id,
            entry.Version,
            "create",
            operation.Next(),
            entry.Source,
            null,
            new(entry.Question, entry.Answer, tags, entry.CreatedUtc, entry.Source),
            entry.CreatedUtc
        );
        await QuestionWrites.Save(db, ct);
        await transaction.CommitAsync(ct);
        await log.Record("question_create", $"question={entry.Id}");
        return entry.Id;
    }

    internal static QuestionEntry NewEntry(CreateQuestionCommand command, DateTimeOffset now, Guid userId)
    {
        var request = command.Request;
        return new QuestionEntry
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Question = QuestionRules.Question(request.Question),
            Answer = QuestionRules.Answer(request.Answer),
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
            Source = QuestionRules.Source(command.Source),
        };
    }
}
