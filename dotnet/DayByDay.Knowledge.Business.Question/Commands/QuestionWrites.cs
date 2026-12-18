using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Commands;

internal static class QuestionWrites
{
    public static async Task<QuestionEntry> Load(
        KnowledgeDbContext db,
        Guid id,
        int version,
        CancellationToken ct
    )
    {
        var entry = await db.Questions.SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new ApiErrorException("question_not_found", 404);
        QuestionRules.CheckVersion(version, entry.Version);
        return entry;
    }

    public static async Task<bool> Save(KnowledgeDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // EF also checks the version at write time in case another client saved after Load.
            throw ApiErrorException.Conflict;
        }
    }
}
