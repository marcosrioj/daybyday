using DayByDay.Automation.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DayByDay.Tools.Migration.Factories;

// Design-time model inspection needs no database connection.
public sealed class AutomationDbContextFactory : IDesignTimeDbContextFactory<AutomationDbContext>
{
    public AutomationDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<AutomationDbContext>()
                .UseNpgsql(AutomationDbContext.ConfigurePostgres)
                .Options
        );
}
