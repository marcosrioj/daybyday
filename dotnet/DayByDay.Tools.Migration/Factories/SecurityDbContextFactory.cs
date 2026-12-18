using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DayByDay.Tools.Migration.Factories;

// Design-time model inspection needs no database connection.
public sealed class SecurityDbContextFactory : IDesignTimeDbContextFactory<SecurityDbContext>
{
    public SecurityDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<SecurityDbContext>()
                .UseNpgsql(SecurityDbContext.ConfigurePostgres)
                .Options
        );
}
