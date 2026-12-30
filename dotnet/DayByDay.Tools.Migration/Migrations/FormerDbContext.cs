using DayByDay.Common.EntityFramework.Core.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Tools.Migration.Migrations;

// A module that had another name before, as a database from then has it: its tables and the history of its migrations are in
// a schema of that name. The migration of the module moves the tables.
internal abstract class FormerDbContext(DbContextOptions options, string schema)
    : ModuleDbContext(options, schema)
{
    // EF finds a history only in the schema of its context, so the rows go there before the module is migrated. The one
    // migration of this context drops the former table.
    public async Task MoveHistory(ModuleDbContext module, CancellationToken ct)
    {
        var history = await MigrationHistory.AsNoTracking().ToListAsync(ct);
        await Database.MigrateAsync(ct);
        await module.MigrationHistory.ExecuteDeleteAsync(ct);
        module.MigrationHistory.AddRange(history);
        await module.SaveChangesAsync(ct);
        module.ChangeTracker.Clear();
    }
}
