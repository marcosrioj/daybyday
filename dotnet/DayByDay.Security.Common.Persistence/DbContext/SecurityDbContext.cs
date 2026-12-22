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
    public DbSet<User> Users => Set<User>();
    public DbSet<UserIdentityEntry> UserIdentities => Set<UserIdentityEntry>();
    public DbSet<IntegrationEntry> Integrations => Set<IntegrationEntry>();
    public DbSet<VariableEntry> Variables => Set<VariableEntry>();
    public DbSet<UserDocumentEntry> UserDocuments => Set<UserDocumentEntry>();
    public DbSet<McpIdempotencyEntry> McpIdempotency => Set<McpIdempotencyEntry>();

    // The user whose activity this context sees. Empty matches nothing, so a context nobody scoped fails closed.
    // Maintenance code that must see every user's rows asks for it with IgnoreQueryFilters.
    public Guid UserScope { get; set; }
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
        modelBuilder.Entity<ActivityEntry>().HasQueryFilter(row => row.UserId == UserScope);
    }
}
