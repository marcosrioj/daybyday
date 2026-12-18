using DayByDay.Knowledge.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DayByDay.Tools.Migration.Factories;

// Design-time model inspection needs no database connection.
public sealed class KnowledgeDbContextFactory : IDesignTimeDbContextFactory<KnowledgeDbContext>
{
    public KnowledgeDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<KnowledgeDbContext>()
                .UseNpgsql(KnowledgeDbContext.ConfigurePostgres)
                .Options
        );
}
