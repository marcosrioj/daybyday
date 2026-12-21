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
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(KnowledgeDbContext).Assembly);
    }
}
