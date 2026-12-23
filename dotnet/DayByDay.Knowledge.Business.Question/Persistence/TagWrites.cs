using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.Projections;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Persistence;

// What renaming and deleting a tag share. Both change every question that carries it.
internal sealed class TagWrites(KnowledgeDbContext db, TimeProvider clock, IChangeLog log)
{
    // The tag as the caller read it, with the questions that carry it.
    public async Task<(string Tag, Guid[] Questions)> Load(Guid id, string revision, CancellationToken ct)
    {
        var questions = new List<Guid>();
        var tag = await TagProjection.Read(db, id, ct, questions);
        return tag.Revision == revision ? (tag.Tag, questions.ToArray()) : throw ApiErrorException.Conflict;
    }

    // A shared rename or removal changes the ordered tag list on every linked question.
    public async Task ChangeQuestions(Guid id, Guid[] questions, string source, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var changed = await db
            .Questions.Where(row => row.QuestionTags.Any(link => link.TagId == id))
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Version, row => row.Version + 1)
                        .SetProperty(row => row.Source, source)
                        .SetProperty(row => row.Agent, db.Agent)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        if (changed != questions.Length)
        {
            throw ApiErrorException.Conflict;
        }
    }

    public async Task Log(string action, Guid id, Guid[] questions, FieldChange change)
    {
        await log.Record(action, $"tag={id}", change);
        await log.RecordMany("question_update", questions.Select(question => $"question={question}"), change);
    }
}
