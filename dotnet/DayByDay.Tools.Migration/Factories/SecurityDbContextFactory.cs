using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DayByDay.Tools.Migration.Factories;

// Scaffolding must work offline without a vault, account or database password.
public sealed class SecurityDbContextFactory : IDesignTimeDbContextFactory<SecurityDbContext>
{
    public SecurityDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<SecurityDbContext>()
                .UseNpgsql(SecurityDbContext.ConfigurePostgres)
                .Options
        );
}
