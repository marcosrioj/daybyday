using DayByDay.Automation.Common.Persistence.Entities;
using DayByDay.Common.EntityFramework.Core.DbContext;
using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace DayByDay.Automation.Common.Persistence.DbContext;

public sealed class AutomationDbContext(DbContextOptions<AutomationDbContext> options)
    : ModuleDbContext(options, "automation"),
        IModuleContext<AutomationDbContext>
{
    public static AutomationDbContext FromOptions(DbContextOptions<AutomationDbContext> options) =>
        new(options);

    public static void ConfigurePostgres(NpgsqlDbContextOptionsBuilder options) =>
        options.MigrationsHistoryTable("ef_migrations", "automation");

    public DbSet<RoutineRow> Routines => Set<RoutineRow>();
    public DbSet<RunRow> Runs => Set<RunRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AutomationDbContext).Assembly);
    }
}
