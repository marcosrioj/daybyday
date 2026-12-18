using DayByDay.Automation.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DayByDay.Tools.Migration.Factories;

// Scaffolding must work offline without a vault, account or database password.
public sealed class AutomationDbContextFactory : IDesignTimeDbContextFactory<AutomationDbContext>
{
    public AutomationDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<AutomationDbContext>()
                .UseNpgsql(AutomationDbContext.ConfigurePostgres)
                .Options
        );
}
