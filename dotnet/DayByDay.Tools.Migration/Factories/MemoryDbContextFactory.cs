using DayByDay.Memory.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DayByDay.Tools.Migration.Factories;

// Design-time model inspection needs no database connection.
public sealed class MemoryDbContextFactory : IDesignTimeDbContextFactory<MemoryDbContext>
{
    public MemoryDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<MemoryDbContext>()
                .UseNpgsql(MemoryDbContext.ConfigurePostgres)
                .Options
        );
}
