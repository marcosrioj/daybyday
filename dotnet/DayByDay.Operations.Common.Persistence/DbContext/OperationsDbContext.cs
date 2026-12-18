using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Operations.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace DayByDay.Operations.Common.Persistence.DbContext;

public sealed class OperationsDbContext(DbContextOptions<OperationsDbContext> options)
    : ModuleDbContext(options, "operations"),
        IModuleContext<OperationsDbContext>
{
    public static OperationsDbContext FromOptions(DbContextOptions<OperationsDbContext> options) =>
        new(options);

    public static void ConfigurePostgres(NpgsqlDbContextOptionsBuilder options) =>
        options.MigrationsHistoryTable("ef_migrations", "operations");

    public DbSet<LockRequest> Locks => Set<LockRequest>();
    public DbSet<BackupRequest> Backups => Set<BackupRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OperationsDbContext).Assembly);
    }
}
