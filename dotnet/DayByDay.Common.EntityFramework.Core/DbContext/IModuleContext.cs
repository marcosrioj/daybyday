using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace DayByDay.Common.EntityFramework.Core.DbContext;

public interface IModuleContext<TContext>
    where TContext : ModuleDbContext
{
    static abstract TContext FromOptions(DbContextOptions<TContext> options);
    static abstract void ConfigurePostgres(NpgsqlDbContextOptionsBuilder options);
}
