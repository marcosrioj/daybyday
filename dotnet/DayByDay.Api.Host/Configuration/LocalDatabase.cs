using Npgsql;

namespace DayByDay.Api.Host.Configuration;

internal static class LocalDatabase
{
    public static NpgsqlDataSource Create()
    {
        var settings = new NpgsqlConnectionStringBuilder
        {
            Host = Environment.GetEnvironmentVariable("PGHOST") ?? "/var/run/postgresql",
            Port = int.Parse(Environment.GetEnvironmentVariable("PGPORT") ?? "5432"),
            Username = Environment.GetEnvironmentVariable("PGUSER") ?? "dayapp",
            Database = Environment.GetEnvironmentVariable("PGDATABASE") ?? "daybyday",
            Pooling = true,
            MaxPoolSize = 16,
            Timeout = 5,
            CommandTimeout = 15,
            IncludeErrorDetail = false,
            LogParameters = false,
        };
        return NpgsqlDataSource.Create(settings.ConnectionString);
    }
}
