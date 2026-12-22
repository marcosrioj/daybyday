using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Knowledge.Business.Question.Persistence;

internal static class QuestionWrites
{
    public static async Task<IDbContextTransaction> Begin(KnowledgeDbContext db, CancellationToken ct)
    {
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Coordinate concurrent first use and last removal of shared names across clients. Tag names belong to one
            // user, so the lock is that user's, and a restore of another user never holds this one back.
            await db.AcquireLock(7443003, db.UserScope, ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public static async Task<QuestionEntry> Load(
        KnowledgeDbContext db,
        Guid id,
        int version,
        CancellationToken ct
    )
    {
        var entry = await db
            .Questions.Include(row => row.QuestionTags)
                .ThenInclude(link => link.Tag)
            .SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new ApiErrorException("question_not_found", 404);
        QuestionRules.CheckVersion(version, entry.Version);
        return entry;
    }

    public static async Task Save(KnowledgeDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // EF also checks the version at write time in case another client saved after Load.
            throw ApiErrorException.Conflict;
        }
    }
}
