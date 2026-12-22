using DayByDay.Common.EntityFramework.Core.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace DayByDay.Knowledge.Common.Persistence.DbContext;

public sealed class KnowledgeDbContext(DbContextOptions<KnowledgeDbContext> options)
    : ModuleDbContext(options, "knowledge"),
        IModuleContext<KnowledgeDbContext>
{
    public static KnowledgeDbContext FromOptions(DbContextOptions<KnowledgeDbContext> options) =>
        new(options);

    public static void ConfigurePostgres(NpgsqlDbContextOptionsBuilder options) =>
        options.MigrationsHistoryTable("ef_migrations", "knowledge");

    public DbSet<QuestionEntry> Questions => Set<QuestionEntry>();

    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<QuestionTag> QuestionTags => Set<QuestionTag>();
    public DbSet<QuestionVersionEntry> QuestionVersions => Set<QuestionVersionEntry>();

    // The user whose rows this context sees. Empty matches nothing, so a context nobody scoped fails closed.
    // Maintenance code that must see every user's rows asks for it with IgnoreQueryFilters.
    public Guid UserScope { get; set; }

    // The connected assistant this context writes for, or null when the user does.
    public string? Agent { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(KnowledgeDbContext).Assembly);
        modelBuilder.Entity<QuestionEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<Tag>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<QuestionVersionEntry>().HasQueryFilter(row => row.UserId == UserScope);
        modelBuilder.Entity<QuestionTag>().HasQueryFilter(link => link.Question.UserId == UserScope);
    }
}
