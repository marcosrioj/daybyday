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

    public DbSet<ActivityEntry> Activity => Set<ActivityEntry>();
    public DbSet<OAuthClientEntry> OAuthClients => Set<OAuthClientEntry>();
    public DbSet<OAuthRequestEntry> OAuthRequests => Set<OAuthRequestEntry>();
    public DbSet<OAuthGrantEntry> OAuthGrants => Set<OAuthGrantEntry>();
    public DbSet<OAuthCodeEntry> OAuthCodes => Set<OAuthCodeEntry>();
    public DbSet<OAuthTokenEntry> OAuthTokens => Set<OAuthTokenEntry>();
    public DbSet<OAuthAuditEntry> OAuthAudit => Set<OAuthAuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SecurityDbContext).Assembly);
    }
}
