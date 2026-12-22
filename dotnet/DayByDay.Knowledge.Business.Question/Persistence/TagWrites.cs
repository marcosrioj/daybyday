using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Projections;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Persistence;

internal sealed class TagWrites(KnowledgeDbContext db, TimeProvider clock, IChangeLog log)
{
    public async Task<bool> Change(
        Guid id,
        string revision,
        string source,
        string? name,
        CancellationToken ct
    )
    {
        QuestionRules.Source(source);
        await using var transaction = await QuestionWrites.Begin(db, ct);
        var affected = new List<Guid>();
        var tag = await TagProjection.Read(db, id, ct, affected);
        if (tag.Revision != revision)
        {
            throw ApiErrorException.Conflict;
        }
        if (tag.Tag == name)
        {
            return true;
        }
        if (name != null && await db.Tags.AnyAsync(row => row.Name == name, ct))
        {
            throw new ApiErrorException("tag_exists", 409);
        }

        // A shared rename or removal changes the ordered tag list on every linked question.
        var now = clock.GetUtcNow();
        var changed = await db
            .Questions.Where(row => row.QuestionTags.Any(link => link.TagId == id))
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(row => row.Version, row => row.Version + 1)
                        .SetProperty(row => row.Source, source)
                        .SetProperty(row => row.Agent, db.Agent)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        if (changed != affected.Count)
        {
            throw ApiErrorException.Conflict;
        }
        var target = db.Tags.Where(row => row.Id == id);
        if (name == null)
        {
            foreach (var batch in affected.Chunk(100))
            {
                await Unlink(id, batch, ct);
            }
            await target.ExecuteDeleteAsync(ct);
        }
        else
        {
            await target.ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Name, name), ct);
        }
        await transaction.CommitAsync(ct);

        var change = new FieldChange("Tag", tag.Tag, name);
        await log.Record(name == null ? "tag_delete" : "tag_update", $"tag={id}", change);
        await log.RecordMany("question_update", affected.Select(question => $"question={question}"), change);
        return true;
    }

    private async Task Unlink(Guid tagId, Guid[] questions, CancellationToken ct)
    {
        // Positions must stay contiguous for backups and unique at every database write.
        // Replace each batch's links in order without loading question or answer text.
        var links = db.QuestionTags.Where(link => questions.Contains(link.QuestionId));
        var remaining = await links
            .AsNoTracking()
            .Where(link => link.TagId != tagId)
            .OrderBy(link => link.QuestionId)
            .ThenBy(link => link.Position)
            .Select(link => new { link.QuestionId, link.TagId })
            .ToArrayAsync(ct);
        await links.ExecuteDeleteAsync(ct);
        foreach (var group in remaining.GroupBy(link => link.QuestionId))
        {
            db.QuestionTags.AddRange(
                group.Select(
                    (link, position) =>
                        new QuestionTag
                        {
                            QuestionId = link.QuestionId,
                            TagId = link.TagId,
                            Position = position,
                        }
                )
            );
        }
        await QuestionWrites.Save(db, ct);
        db.ChangeTracker.Clear();
    }
}
