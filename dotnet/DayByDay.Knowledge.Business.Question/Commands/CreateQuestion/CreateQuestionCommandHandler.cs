using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Knowledge.Common.Persistence.Text;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;

// The same question is kept once. A request for one that is already there answers it and changes nothing.
internal sealed class CreateQuestionCommandHandler(
    KnowledgeDbContext db,
    IUserKeys keys,
    TimeProvider clock,
    QuestionOperation operation,
    IChangeLog log,
    UserLimits? limits = null
) : IRequestHandler<CreateQuestionCommand, Guid>
{
    public async Task<Guid> Handle(CreateQuestionCommand command, CancellationToken ct)
    {
        operation.Creating();
        var entry = NewEntry(command, clock.GetUtcNow(), db.UserScope);
        entry.Agent = db.Agent;
        var tags = QuestionRules.Tags(command.Request.Tags);
        var key = await keys.Get(db.UserScope, ct);

        await using var transaction = await QuestionWrites.Begin(db, ct);
        // The write lock covers this check, so two requests at the same moment make one question.
        if (await Same(entry.Question, key, ct) is { } existing)
        {
            return operation.Found(existing);
        }
        // A user keeps a bounded number of questions. The count runs under the write lock, so it cannot be raced.
        if (limits is { Questions: > 0 } && await db.Questions.CountAsync(ct) >= limits.Questions)
        {
            throw new ApiErrorException("question_limit", 409);
        }
        await QuestionTags.Assign(db, entry, tags, ct);
        QuestionHistory.Record(
            db,
            key,
            entry.Id,
            entry.Version,
            "create",
            operation.Next(),
            entry.Source,
            null,
            new(entry.Question, entry.Answer, tags, entry.CreatedUtc, entry.Source),
            entry.CreatedUtc
        );
        key.Seal(entry);
        db.Questions.Add(entry);
        await QuestionWrites.Save(db, ct);
        await transaction.CommitAsync(ct);
        await log.Record("question_create", $"question={entry.Id}");
        return entry.Id;
    }

    // The question with this text, without case, accents or repeated spaces. The digest leads to it. A user without a key has
    // no digests, so all of their questions, which are plain, are compared here. Records from before this rule can repeat a
    // question, and then the latest one answers.
    private async Task<Guid?> Same(string question, UserKey? key, CancellationToken ct)
    {
        var wanted = AccentFolding.Plain(question);
        var digest = key.DigestQuestion(question);
        var rows = db
            .Questions.AsNoTracking()
            .Where(row => row.Digest == digest)
            .OrderByDescending(row => row.UpdatedUtc)
            .ThenByDescending(row => row.Id)
            .Select(row => new { row.Id, row.Question })
            .AsAsyncEnumerable();
        await foreach (var row in rows.WithCancellation(ct))
        {
            if (AccentFolding.Plain(key.OpenQuestion(row.Id, row.Question)) == wanted)
            {
                return row.Id;
            }
        }
        return null;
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
