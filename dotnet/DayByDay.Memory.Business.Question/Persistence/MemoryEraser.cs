using DayByDay.Memory.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Memory.Business.Question.Persistence;

// Removes everything a user wrote when that user is removed.
internal sealed class MemoryEraser(IDbContextFactory<MemoryDbContext> factory) : IUserDataEraser
{
    public string Module => "memory";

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
