using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace DayByDay.Security.Common.Persistence.DbContext;

public sealed class SecurityDbContext(DbContextOptions<SecurityDbContext> options)
    : ModuleDbContext(options, "security"),
        IModuleContext<SecurityDbContext>
{
    public static SecurityDbContext FromOptions(DbContextOptions<SecurityDbContext> options) => new(options);

    public static void ConfigurePostgres(NpgsqlDbContextOptionsBuilder options) =>
        options.MigrationsHistoryTable("ef_migrations", "security");

    public DbSet<Owner> Owners => Set<Owner>();
    public DbSet<McpGrant> McpGrants => Set<McpGrant>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SecurityDbContext).Assembly);
    }
}
