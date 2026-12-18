using DayByDay.Security.Common.Domain;
using Npgsql;

namespace DayByDay.Api.Host.Configuration;

internal static class LocalDatabase
{
    public static NpgsqlDataSource Create(Machine machine)
    {
        var settings = new NpgsqlConnectionStringBuilder
        {
            Host = Environment.GetEnvironmentVariable("PGHOST") ?? "postgres",
            Port = int.Parse(Environment.GetEnvironmentVariable("PGPORT") ?? "5432"),
            Username = Environment.GetEnvironmentVariable("PGUSER") ?? "dayapp",
            Database = Environment.GetEnvironmentVariable("PGDATABASE") ?? "daybyday",
            Password = machine.Read("database"),
            Pooling = true,
            MaxPoolSize = 16,
            Timeout = 5,
            CommandTimeout = 15,
            IncludeErrorDetail = false,
            LogParameters = false,
            RequireAuth = "ScramSHA256",
        };
        return NpgsqlDataSource.Create(settings.ConnectionString);
    }
}
