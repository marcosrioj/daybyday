using System.Data.Common;
using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity;

// Encrypts the text of every activity entry of a user with their new key.
internal sealed class ActivitySealer : IUserDataSealer
{
    public string Module => "security";

    public async Task Seal(
        Guid userId,
        UserKey? current,
        UserKey next,
        DbTransaction transaction,
        CancellationToken ct
    )
    {
        await using var db = ModuleDbContext.Create<SecurityDbContext>(transaction.Connection!);
        await db.Database.UseTransactionAsync(transaction, ct);
        db.UserScope = userId;
        await db.Rewrite(
            db.Activity,
            row =>
            {
                current.Open(row);
                next.Seal(row);
            },
            ct
        );
    }
}
