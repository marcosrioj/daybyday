using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Memory.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace DayByDay.Tools.Migration.Migrations;

// The memory module was called Knowledge until December 30, 2026. A database from before then has its tables and the history
// of its migrations in a schema of that name, and its connected assistants have permissions of that name. The migration of the
// module moves the tables. This context does the rest, and only for such a database.
internal sealed class FormerMemoryDbContext(DbContextOptions<FormerMemoryDbContext> options)
    : ModuleDbContext(options, "knowledge"),
        IModuleContext<FormerMemoryDbContext>
{
    public static FormerMemoryDbContext FromOptions(DbContextOptions<FormerMemoryDbContext> options) =>
        new(options);

    // EF creates this table for the migration below, and the module goes on with it.
    public static void ConfigurePostgres(NpgsqlDbContextOptionsBuilder options) =>
        MemoryDbContext.ConfigurePostgres(options);

    // EF finds a history only in the schema of its context, so the rows go there before the module is migrated.
    public async Task MoveHistory(MemoryDbContext memory, CancellationToken ct)
    {
        var history = await MigrationHistory.AsNoTracking().ToListAsync(ct);
        await Database.MigrateAsync(ct);
        await memory.MigrationHistory.ExecuteDeleteAsync(ct);
        memory.MigrationHistory.AddRange(history);
        await memory.SaveChangesAsync(ct);
    }

    // The assistants stay connected, with the same permissions under the names of today.
    public static async Task RenamePermissions(SecurityDbContext security, CancellationToken ct)
    {
        const string former = "knowledge:";
        const string present = "memory:";
        await security.OAuthRequests.ExecuteUpdateAsync(
            set => set.SetProperty(row => row.Scopes, row => row.Scopes.Replace(former, present)),
            ct
        );
        await security.OAuthGrants.ExecuteUpdateAsync(
            set => set.SetProperty(row => row.Scopes, row => row.Scopes.Replace(former, present)),
            ct
        );
        await security.OAuthTokens.ExecuteUpdateAsync(
            set => set.SetProperty(row => row.Scopes, row => row.Scopes.Replace(former, present)),
            ct
        );
    }

    [DbContext(typeof(FormerMemoryDbContext))]
    [Migration("20261230000000_FormerMemory")]
    private sealed class DropHistory : Microsoft.EntityFrameworkCore.Migrations.Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.DropTable(name: "ef_migrations", schema: "knowledge");
    }
}
