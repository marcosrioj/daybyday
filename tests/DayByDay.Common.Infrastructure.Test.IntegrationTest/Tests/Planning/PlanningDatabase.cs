using System.Diagnostics;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// A disposable PostgreSQL server on a private socket, started from the repository's local distribution
// or from PATH. Tests skip when no server binaries exist. Each test uses its own user ID, so none needs cleanup.
public sealed class PlanningDatabase : IAsyncLifetime
{
    private static readonly string? Bin = FindBin();
    private string? root;
    private int port;

    public NpgsqlDataSource? Source { get; private set; }

    public static bool Available => Bin != null;

    private static string? FindBin()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            var local = Path.Combine(folder.FullName, ".tools", "postgres", "bin");
            if (File.Exists(Path.Combine(local, "initdb")))
            {
                return local;
            }
        }
        foreach (var path in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':'))
        {
            if (path.Length > 0 && File.Exists(Path.Combine(path, "initdb")))
            {
                return path;
            }
        }
        return null;
    }

    public async Task InitializeAsync()
    {
        if (Bin == null)
        {
            return;
        }
        root = Directory.CreateTempSubdirectory("day-plan-").FullName;
        port = 55000 + Random.Shared.Next(1, 900);
        await Run(
            "initdb",
            "-D",
            root + "/data",
            "--username=postgres",
            "--auth-local=trust",
            "--auth-host=reject",
            "--locale=C",
            "-E",
            "UTF8"
        );
        await Run(
            "pg_ctl",
            "-D",
            root + "/data",
            "-l",
            root + "/server.log",
            "-o",
            $"-k {root} -h '' -p {port}",
            "-w",
            "start"
        );
        await Run("createdb", "-h", root, "-p", port.ToString(), "-U", "postgres", "daybyday");
        Source = new NpgsqlDataSourceBuilder(
            $"Host={root};Port={port};Username=postgres;Database=daybyday;Pooling=true;Maximum Pool Size=20"
        ).Build();
        await using var context = Context(Source);
        await context.Database.MigrateAsync();
        await using var knowledge = KnowledgeContext(Source);
        await knowledge.Database.MigrateAsync();
        await using var security = SecurityContext(Source);
        await security.Database.MigrateAsync();
    }

    // Runs the server's own psql tool for maintenance that has no EF Core form, such as collecting planner
    // statistics after a bulk load. It only ever targets this disposable server.
    public Task Maintain(string command) =>
        Run("psql", "-h", root!, "-p", port.ToString(), "-U", "postgres", "-d", "daybyday", "-c", command);

    public static SecurityDbContext SecurityContext(NpgsqlDataSource source) =>
        new(
            new DbContextOptionsBuilder<SecurityDbContext>()
                .UseNpgsql(source, SecurityDbContext.ConfigurePostgres)
                .Options
        );

    public static KnowledgeDbContext KnowledgeContext(NpgsqlDataSource source) =>
        new(
            new DbContextOptionsBuilder<KnowledgeDbContext>()
                .UseNpgsql(source, KnowledgeDbContext.ConfigurePostgres)
                .Options
        );

    public static PlanningDbContext Context(NpgsqlDataSource source) =>
        new(
            new DbContextOptionsBuilder<PlanningDbContext>()
                .UseNpgsql(source, PlanningDbContext.ConfigurePostgres)
                .Options
        );

    private async Task Run(string tool, params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Bin!, tool))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        start.Environment["LD_LIBRARY_PATH"] = Path.Combine(Bin!, "..", "lib");
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{tool} failed: {await error}{await output}");
        }
    }

    public async Task DisposeAsync()
    {
        if (Source != null)
        {
            await Source.DisposeAsync();
        }
        if (root != null)
        {
            await Run("pg_ctl", "-D", root + "/data", "-m", "immediate", "-w", "stop");
            Directory.Delete(root, true);
        }
    }
}

[CollectionDefinition("planning")]
public sealed class PlanningCollection : ICollectionFixture<PlanningDatabase>;

public sealed class PlanningFactAttribute : FactAttribute
{
    public PlanningFactAttribute()
    {
        if (!PlanningDatabase.Available)
        {
            Skip = "Needs PostgreSQL binaries in .tools/postgres or on PATH.";
        }
    }
}
