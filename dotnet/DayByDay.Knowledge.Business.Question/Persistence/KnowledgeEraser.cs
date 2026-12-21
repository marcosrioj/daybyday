using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Knowledge.Business.Question.Persistence;

// Removes everything a user wrote when the owner removes that user.
internal sealed class KnowledgeEraser(IDbContextFactory<KnowledgeDbContext> factory) : IUserDataEraser
{
    public string Module => "knowledge";

    public async Task Erase(Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.UserScope = userId;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.QuestionVersions.ExecuteDeleteAsync(ct);
        await db.QuestionTags.ExecuteDeleteAsync(ct);
        await db.Questions.ExecuteDeleteAsync(ct);
        await db.Tags.ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
