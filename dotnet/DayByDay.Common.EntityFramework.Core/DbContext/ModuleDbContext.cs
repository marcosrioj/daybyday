using System.Data.Common;
using DayByDay.Common.EntityFramework.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Common.EntityFramework.Core.DbContext;

public abstract class ModuleDbContext(DbContextOptions options, string schema)
    : Microsoft.EntityFrameworkCore.DbContext(options)
{
    public string Schema => schema;
    public DbSet<SchemaVersion> SchemaVersions => Set<SchemaVersion>();
    public DbSet<MigrationEntry> MigrationHistory => Set<MigrationEntry>();

    public static TContext Create<TContext>(DbConnection connection)
        where TContext : ModuleDbContext, IModuleContext<TContext> =>
        TContext.FromOptions(
            new DbContextOptionsBuilder<TContext>().UseNpgsql(connection, TContext.ConfigurePostgres).Options
        );

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // The backup compatibility marker has its own lifecycle, independent of EF migration IDs.
        var marker = modelBuilder.Entity<SchemaVersion>();
        marker.ToTable("migrations", schema);
        marker.HasKey(entry => entry.Version).HasName("migrations_pkey");
        marker.Property(entry => entry.Version).HasColumnName("version").ValueGeneratedNever();
        marker.HasData(new SchemaVersion { Version = 1 });

        var history = modelBuilder.Entity<MigrationEntry>();
        history.ToTable("ef_migrations", schema, table => table.ExcludeFromMigrations());
        history.HasKey(entry => entry.MigrationId);
        history.Property(entry => entry.MigrationId).HasMaxLength(150);
        history.Property(entry => entry.ProductVersion).HasMaxLength(32);

        modelBuilder.Entity<LockResult>().HasNoKey().ToView((string?)null);
        modelBuilder.HasDbFunction(() => AdvisoryLock(default)).HasName("pg_advisory_xact_lock").IsBuiltIn();
        modelBuilder.HasDbFunction(() => RotationLock()).HasSchema("security").HasName("lock_for_rotation");
    }

    private sealed class LockResult
    {
        public bool Granted { get; init; }
    }

    private IQueryable<LockResult> AdvisoryLock(long key) => FromExpression(() => AdvisoryLock(key));

    private IQueryable<LockResult> RotationLock() => FromExpression(() => RotationLock());

    public async Task AcquireLock(long key, CancellationToken ct)
    {
        if (Database.CurrentTransaction == null || !await AdvisoryLock(key).AnyAsync(ct))
        {
            throw new InvalidOperationException("A transaction lock is required.");
        }
    }

    public async Task RequireOfflineRotation(CancellationToken ct)
    {
        if (Database.CurrentTransaction == null || !await RotationLock().AnyAsync(ct))
        {
            throw new InvalidOperationException("Key rotation requires an offline installation.");
        }
    }
}
