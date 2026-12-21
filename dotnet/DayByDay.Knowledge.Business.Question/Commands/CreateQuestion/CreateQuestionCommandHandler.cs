using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;

internal sealed class CreateQuestionCommandHandler(
    KnowledgeDbContext db,
    TimeProvider clock,
    QuestionOperation operation,
    IChangeLog log,
    MemberLimits? limits = null
) : IRequestHandler<CreateQuestionCommand, Guid>
{
    public async Task<Guid> Handle(CreateQuestionCommand command, CancellationToken ct)
    {
        var entry = NewEntry(command, clock.GetUtcNow(), db.UserScope);
        var tags = QuestionRules.Tags(command.Request.Tags);

        await using var transaction = await QuestionWrites.Begin(db, ct);
        // A member keeps a bounded number of questions. The count runs under the write lock, so it cannot be raced.
        if (
            limits is { Questions: > 0 }
            && !UserRoles.IsOwner(db.UserScope)
            && await db.Questions.CountAsync(ct) >= limits.Questions
        )
        {
            throw new ApiErrorException("question_limit", 409);
        }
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
