using DayByDay.Planning.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DayByDay.Tools.Migration.Factories;

// Scaffolding must work offline without a vault, account or database password.
public sealed class PlanningDbContextFactory : IDesignTimeDbContextFactory<PlanningDbContext>
{
    public PlanningDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<PlanningDbContext>()
                .UseNpgsql(PlanningDbContext.ConfigurePostgres)
                .Options
        );
}
