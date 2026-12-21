using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace DayByDay.Planning.Common.Persistence.DbContext;

public sealed class PlanningDbContext(DbContextOptions<PlanningDbContext> options)
    : ModuleDbContext(options, "planning"),
        IModuleContext<PlanningDbContext>
{
    public static PlanningDbContext FromOptions(DbContextOptions<PlanningDbContext> options) => new(options);

    public static void ConfigurePostgres(NpgsqlDbContextOptionsBuilder options) =>
        options.MigrationsHistoryTable("ef_migrations", "planning");

    public DbSet<TaskListEntry> TaskLists => Set<TaskListEntry>();
    public DbSet<TaskEntry> Tasks => Set<TaskEntry>();
    public DbSet<TaskItemEntry> TaskItems => Set<TaskItemEntry>();
    public DbSet<CalendarEntry> Calendars => Set<CalendarEntry>();
    public DbSet<EventEntry> Events => Set<EventEntry>();
    public DbSet<AttachmentEntry> Attachments => Set<AttachmentEntry>();
    public DbSet<RecordVersionEntry> RecordVersions => Set<RecordVersionEntry>();
    public DbSet<SyncQueueEntry> SyncQueue => Set<SyncQueueEntry>();
    public DbSet<SyncCursorEntry> SyncCursors => Set<SyncCursorEntry>();
    public DbSet<SyncChannelEntry> SyncChannels => Set<SyncChannelEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlanningDbContext).Assembly);
    }
}
