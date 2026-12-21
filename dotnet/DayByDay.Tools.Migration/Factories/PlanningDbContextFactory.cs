using DayByDay.Planning.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DayByDay.Tools.Migration.Factories;

// Design-time model inspection needs no database connection.
public sealed class PlanningDbContextFactory : IDesignTimeDbContextFactory<PlanningDbContext>
{
    public PlanningDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<PlanningDbContext>()
                .UseNpgsql(PlanningDbContext.ConfigurePostgres)
                .Options
        );
}
