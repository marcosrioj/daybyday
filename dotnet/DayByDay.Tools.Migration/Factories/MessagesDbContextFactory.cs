using DayByDay.Messages.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DayByDay.Tools.Migration.Factories;

// Design-time model inspection needs no database connection.
public sealed class MessagesDbContextFactory : IDesignTimeDbContextFactory<MessagesDbContext>
{
    public MessagesDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<MessagesDbContext>()
                .UseNpgsql(MessagesDbContext.ConfigurePostgres)
                .Options
        );
}
