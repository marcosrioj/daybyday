using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Commands.DeleteTag;

// The questions stay. Only their tag goes.
internal sealed class DeleteTagCommandHandler(KnowledgeDbContext db, TagWrites tags)
    : IRequestHandler<DeleteTagCommand, bool>
{
    public async Task<bool> Handle(DeleteTagCommand command, CancellationToken ct)
    {
        var source = QuestionRules.Source(command.Source);
        await using var transaction = await QuestionWrites.Begin(db, ct);
        var (tag, questions) = await tags.Load(command.Id, command.Revision, ct);
        await tags.ChangeQuestions(command.Id, questions, source, ct);
        foreach (var batch in questions.Chunk(100))
        {
            await Unlink(command.Id, batch, ct);
        }
        await db.Tags.Where(row => row.Id == command.Id).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        await tags.Log("tag_delete", command.Id, questions, new("Tag", tag, null));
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
