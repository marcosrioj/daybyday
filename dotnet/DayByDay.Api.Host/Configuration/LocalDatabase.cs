using Npgsql;

namespace DayByDay.Api.Host.Configuration;

// The application's one PostgreSQL connection, from the standard PG* environment variables: PGHOST, PGPORT, PGUSER,
// PGPASSWORD, PGDATABASE and PGSSLMODE (disable, prefer, require, verify-ca or verify-full). A PGHOST that starts with
// a slash is a Unix socket folder, which only a disposable test database uses. Nothing is read from a file.
internal static class LocalDatabase
{
    public static NpgsqlDataSource Create()
    {
        var settings = new NpgsqlConnectionStringBuilder
        {
            Host = Environment.GetEnvironmentVariable("PGHOST") ?? "localhost",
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
        if (Environment.GetEnvironmentVariable("PGPASSWORD") is { Length: > 0 } password)
        {
            settings.Password = password;
        }
        if (Environment.GetEnvironmentVariable("PGSSLMODE") is { Length: > 0 } mode)
        {
            settings.SslMode = Enum.Parse<SslMode>(mode.Replace("-", ""), ignoreCase: true);
        }
        return NpgsqlDataSource.Create(settings.ConnectionString);
    }
}
