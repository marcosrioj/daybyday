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

    // PostgreSQL's built-in translate(), used to match text without accents. It needs no extension.
    public static string Translate(string text, string from, string to) =>
        throw new NotSupportedException("Use this function only inside a query.");

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder
            .HasDbFunction(() => Translate(default!, default!, default!))
            .HasName("translate")
            .IsBuiltIn();
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlanningDbContext).Assembly);
    }
}
