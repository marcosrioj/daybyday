using DayByDay.Sms.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DayByDay.Tools.Migration.Factories;

// Design-time model inspection needs no database connection.
public sealed class SmsDbContextFactory : IDesignTimeDbContextFactory<SmsDbContext>
{
    public SmsDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SmsDbContext>().UseNpgsql(SmsDbContext.ConfigurePostgres).Options);
}
