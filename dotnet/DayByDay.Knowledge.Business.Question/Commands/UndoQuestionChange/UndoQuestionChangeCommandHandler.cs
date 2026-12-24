using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Commands.UndoQuestionChange;

// Reverses one operation as a whole. A question changed since the operation makes the undo fail untouched.
internal sealed class UndoQuestionChangeCommandHandler(
    KnowledgeDbContext db,
    IUserKeys keys,
    TimeProvider clock,
    IHttpContextAccessor http,
    IChangeLog? log = null
) : IRequestHandler<UndoQuestionChangeCommand, QuestionUndoResultDto>
{
    public async Task<QuestionUndoResultDto> Handle(UndoQuestionChangeCommand command, CancellationToken ct)
    {
        var key = await keys.Get(db.UserScope, ct);
        await using var transaction = await QuestionWrites.Begin(db, ct);
        var open = db.QuestionVersions.Where(row => row.UndoneUtc == null);
        var operation = command.OperationId;
        if (operation == null)
        {
            if (command.QuestionId is { } id)
            {
                open = open.Where(row => row.QuestionId == id);
            }
            operation = (
                await open.OrderByDescending(row => row.CreatedUtc)
                    .ThenByDescending(row => row.RecordVersion)
                    .FirstOrDefaultAsync(ct)
            )?.OperationId
                ?? throw new ApiErrorException("nothing_to_undo", 404);
        }
        var steps = await db
            .QuestionVersions.Where(row => row.UndoneUtc == null && row.OperationId == operation)
            .OrderByDescending(row => row.RecordVersion)
            .ThenByDescending(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        if (steps.Length == 0)
        {
            throw new ApiErrorException("nothing_to_undo", 404);
        }

        // Every record must still be in the state the operation left it, or nothing is changed. A batch can change one
        // question more than once, and its last step there, which comes first, is that state.
        var stale = new List<string>();
        foreach (var step in steps.DistinctBy(step => step.QuestionId))
        {
            var row = await db
                .Questions.AsNoTracking()
                .Include(item => item.QuestionTags)
                    .ThenInclude(link => link.Tag)
                .FirstOrDefaultAsync(item => item.Id == step.QuestionId, ct);
            var expected = step.Operation == "delete" ? null : (int?)step.RecordVersion;
            // A question changed and then changed back is in the state the operation left it.
            var inPlace =
                row == null
                    ? expected == null
                    : row.Version == expected
                        || QuestionSnapshot.SameContent(
                            QuestionSnapshot.Of(row, key),
                            QuestionSnapshot.After(step, key)
                        );
            if (!inPlace)
            {
                stale.Add(step.QuestionId.ToString("D"));
            }
        }
        if (stale.Count > 0)
        {
            throw new ApiErrorException("revision_conflict", 409)
            {
                Details = new Dictionary<string, object?> { ["changedSince"] = stale.ToArray() },
            };
        }

        var now = clock.GetUtcNow();
        var next = Guid.NewGuid();
        var source = http.HttpContext?.Request.Headers.ContainsKey("Authorization") == true ? "mcp" : "web";
        foreach (var step in steps)
        {
            await Restore(step, key, now, next, source, ct);
            step.UndoneUtc = now;
        }
        await QuestionWrites.Save(db, ct);
        await transaction.CommitAsync(ct);
        var records = steps.Select(step => step.QuestionId).Distinct().ToArray();
        if (log != null)
        {
            await log.RecordMany(
                "undo_last",
                records.Select(id => $"question={id}"),
                UndoneChange.Of(steps.Length, records.Length)
            );
        }
        return new(next, records);
    }

    // The undo checked that the question is in the state the step left it, so any version is the right one to restore.
    private async Task<QuestionEntry> Current(Guid id, CancellationToken ct) =>
        await db
            .Questions.Include(item => item.QuestionTags)
                .ThenInclude(link => link.Tag)
            .SingleAsync(item => item.Id == id, ct);

    private async Task Restore(
        QuestionVersionEntry step,
        UserKey? key,
        DateTimeOffset now,
        Guid operation,
        string source,
        CancellationToken ct
    )
    {
        var before = QuestionSnapshot.Before(step, key);
        if (step.Operation == "create")
        {
            // Undoing a create removes the question. Its history stays, so undoing again brings it back.
            var entry = await Current(step.QuestionId, ct);
            var tags = entry.QuestionTags.Select(link => link.TagId).ToArray();
            QuestionHistory.Record(
                db,
                key,
                entry.Id,
                entry.Version + 1,
                "delete",
                operation,
                source,
                QuestionSnapshot.Of(entry, key),
                null,
                now
            );
            db.Questions.Remove(entry);
            await QuestionWrites.Save(db, ct);
            await QuestionTags.RemoveUnused(db, tags, ct);
            return;
        }
        if (step.Operation == "delete")
        {
            var restored = new QuestionEntry
            {
                Id = step.QuestionId,
                UserId = db.UserScope,
                Question = before!.Question,
                Answer = before.Answer,
                Version = step.RecordVersion,
                CreatedUtc = before.CreatedUtc,
                UpdatedUtc = now,
                Source = source,
                Agent = db.Agent,
            };
            await QuestionTags.Assign(db, restored, QuestionRules.Tags(before.Tags), ct);
            key.Seal(restored);
            db.Questions.Add(restored);
            QuestionHistory.Record(
                db,
                key,
                restored.Id,
                restored.Version,
                "create",
                operation,
                source,
                null,
                before with
                {
                    Source = source,
                },
                now
            );
            return;
        }
        var row = await Current(step.QuestionId, ct);
        var current = QuestionSnapshot.Of(row, key);
        row.Question = before!.Question;
        row.Answer = before.Answer;
        key.Seal(row);
        row.Source = source;
        row.Agent = db.Agent;
        row.Version++;
        row.UpdatedUtc = now;
        QuestionHistory.Record(
            db,
            key,
            row.Id,
            row.Version,
            "update",
            operation,
            source,
            current,
            new(before.Question, before.Answer, before.Tags, row.CreatedUtc, source),
            now
        );
        if (!current.Tags.SequenceEqual(before.Tags))
        {
            var previous = row.QuestionTags.Select(link => link.TagId).ToArray();
            row.QuestionTags.Clear();
            await QuestionWrites.Save(db, ct);
            await QuestionTags.Assign(db, row, QuestionRules.Tags(before.Tags), ct);
            await QuestionWrites.Save(db, ct);
            await QuestionTags.RemoveUnused(db, previous, ct);
        }
    }
}
