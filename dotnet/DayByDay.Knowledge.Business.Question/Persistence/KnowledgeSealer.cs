using System.Data.Common;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Persistence;

// Encrypts every question, answer and step of the history of a user with their new key.
internal sealed class KnowledgeSealer : IUserDataSealer
{
    public string Module => "knowledge";

    public async Task Seal(
        Guid userId,
        UserKey? current,
        UserKey next,
        DbTransaction transaction,
        CancellationToken ct
    )
    {
        await using var db = ModuleDbContext.Create<KnowledgeDbContext>(transaction.Connection!);
        await db.Database.UseTransactionAsync(transaction, ct);
        db.UserScope = userId;
        await db.AcquireLock(QuestionWrites.Lock, userId, ct);
        await db.Rewrite(
            db.Questions,
            row =>
            {
                current.Open(row);
                next.Seal(row);
            },
            ct
        );
        await db.Rewrite(
            db.QuestionVersions,
            row =>
            {
                current.Open(row);
                next.Seal(row);
            },
            ct
        );
    }
}
