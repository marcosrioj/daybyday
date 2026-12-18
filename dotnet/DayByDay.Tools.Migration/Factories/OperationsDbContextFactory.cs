using DayByDay.Operations.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DayByDay.Tools.Migration.Factories;

// Scaffolding must work offline without a vault, account or database password.
public sealed class OperationsDbContextFactory : IDesignTimeDbContextFactory<OperationsDbContext>
{
    public OperationsDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<OperationsDbContext>()
                .UseNpgsql(OperationsDbContext.ConfigurePostgres)
                .Options
        );
}
