using System.Diagnostics;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Memory.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// A disposable PostgreSQL server on a private socket, started from the repository's local distribution
// or from PATH. Tests skip when no server binaries exist. Each test uses its own user ID, so none needs cleanup.
public sealed class PlanningDatabase : IAsyncLifetime
{
    private const string Scripts = "devops/local/docker/";
    private static readonly string? Bin = FindBin();
    private string? root;
    private int port;

    // Connects as the running app with the permissions it has when it is installed, so a write that an installation would
    // refuse fails in a test too.
    public NpgsqlDataSource? Source { get; private set; }

    public static bool Available => Bin != null;

    private static string? FindBin()
    {
        if (Above(Path.Combine(".tools", "postgres", "bin", "initdb")) is { } local)
        {
            return Path.GetDirectoryName(local);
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

    // A file of the repository, found from the folder of the built tests.
    private static string? Above(string path)
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            var file = Path.Combine(folder.FullName, path);
            if (File.Exists(file))
            {
                return file;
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
        await Script("daybyday", "roles.sql");
        Source = await Prepare("daybyday", 20);
    }

    // Migrates an empty database as its owner and answers the connections of the running app. A test of an update fills the
    // database of the earlier version first.
    private async Task<NpgsqlDataSource> Prepare(
        string database,
        int pool,
        Func<NpgsqlDataSource, Task>? earlier = null
    )
    {
        await using (var owner = Connect("postgres", database, 2))
        {
            if (earlier != null)
            {
                await earlier(owner);
            }
            await Migrate(owner);
        }
        await Script(database, "permissions.sql");
        return Connect("dayapp", database, pool);
    }

    private NpgsqlDataSource Connect(string role, string database, int pool) =>
        new NpgsqlDataSourceBuilder(
            $"Host={root};Port={port};Username={role};Database={database};Pooling=true;Maximum Pool Size={pool}"
        ).Build();

    private static async Task Migrate(NpgsqlDataSource owner)
    {
        await using var planning = Context(owner);
        await planning.Database.MigrateAsync();
        await using var memory = MemoryContext(owner);
        await memory.Database.MigrateAsync();
        await using var security = SecurityContext(owner);
        await security.Database.MigrateAsync();
        await using var messages = MessagesContext(owner);
        await messages.Database.MigrateAsync();
    }

    private Task Script(string database, string name) =>
        Run(
            "psql",
            "-h",
            root!,
            "-p",
            port.ToString(),
            "-U",
            "postgres",
            "-d",
            database,
            "-Xqf",
            Above(Scripts + name)!
        );

    // The account that a signed-in user has, with a key of its own like every new one. A token or a session counts only
    // while its account exists.
    public static void AddUser(NpgsqlDataSource source, Guid id, bool encrypted = true)
    {
        using var db = SecurityContext(source);
        if (db.Users.Any(user => user.Id == id))
        {
            return;
        }
        db.Users.Add(
            new User
            {
                Id = id,
                Email = $"{id:N}@example.test",
                Role = UserRoles.User,
                CreatedUtc = DateTimeOffset.UnixEpoch,
                EncryptionKey = encrypted
                    ? TestKeys.Stored(source).Create(db, id, default).GetAwaiter().GetResult().Stored
                    : null,
            }
        );
        db.SaveChanges();
    }

    // A database of its own on the same disposable server, migrated and empty, for a test whose result depends on
    // counting everything that exists (sign-up limits). It is dropped when the test is done, so it never sees rows that
    // other tests left behind and leaves none for them.
    public async Task<IsolatedDatabase> Isolated(Func<NpgsqlDataSource, Task>? earlier = null)
    {
        var name = "iso_" + Guid.NewGuid().ToString("N");
        await Run("createdb", "-h", root!, "-p", port.ToString(), "-U", "postgres", name);
        var source = await Prepare(name, 10, earlier);
        return new IsolatedDatabase(
            source,
            () => Run("pg_dump", "-h", root!, "-p", port.ToString(), "-U", "postgres", name),
            command =>
                Run(
                    "psql",
                    "-h",
                    root!,
                    "-p",
                    port.ToString(),
                    "-U",
                    "postgres",
                    "-v",
                    "ON_ERROR_STOP=1",
                    "-d",
                    name,
                    "-c",
                    command
                ),
            async () =>
            {
                await source.DisposeAsync();
                await Run("dropdb", "-h", root!, "-p", port.ToString(), "-U", "postgres", "--force", name);
            }
        );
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

    public static MemoryDbContext MemoryContext(NpgsqlDataSource source) =>
        new(
            new DbContextOptionsBuilder<MemoryDbContext>()
                .UseNpgsql(source, MemoryDbContext.ConfigurePostgres)
                .Options
        );

    // The memory module as an installation from before December 30, 2026 has it. It was called Knowledge, and its tables and
    // the history of its migrations were in a schema of that name.
    public static async Task MigrateFormerMemory(
        NpgsqlDataSource owner,
        string migration = "20261224082016_Encryption"
    )
    {
        await using var memory = new MemoryDbContext(
            new DbContextOptionsBuilder<MemoryDbContext>()
                .UseNpgsql(owner, options => options.MigrationsHistoryTable("ef_migrations", "knowledge"))
                .Options
        );
        await memory.GetService<IMigrator>().MigrateAsync(migration);
    }

    // The messages module as an installation from before December 31, 2026 has it. It held text messages only, in a schema of
    // their own with the history of its migrations.
    public static async Task MigrateFormerSms(
        NpgsqlDataSource owner,
        string migration = "20261229194901_FreeMessages"
    )
    {
        await using var sms = new MessagesDbContext(
            new DbContextOptionsBuilder<MessagesDbContext>()
                .UseNpgsql(owner, options => options.MigrationsHistoryTable("ef_migrations", "sms"))
                .Options
        );
        await sms.GetService<IMigrator>().MigrateAsync(migration);
    }

    public static PlanningDbContext Context(NpgsqlDataSource source) =>
        new(
            new DbContextOptionsBuilder<PlanningDbContext>()
                .UseNpgsql(source, PlanningDbContext.ConfigurePostgres)
                .Options
        );

    public static MessagesDbContext MessagesContext(NpgsqlDataSource source) =>
        new(
            new DbContextOptionsBuilder<MessagesDbContext>()
                .UseNpgsql(source, MessagesDbContext.ConfigurePostgres)
                .Options
        );

    private async Task<string> Run(string tool, params string[] arguments)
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
        return await output;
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

public sealed class IsolatedDatabase(
    NpgsqlDataSource source,
    Func<Task<string>> dump,
    Func<string, Task> maintain,
    Func<Task> drop
) : IAsyncDisposable
{
    public NpgsqlDataSource Source { get; } = source;

    // Everything in this database as text, which is what anyone sees who gets a copy of it.
    public Task<string> Dump() => dump();

    // Runs a command as the owner of the server, such as one that makes a table refuse what the application writes.
    public Task Maintain(string command) => maintain(command);

    public async ValueTask DisposeAsync() => await drop();
}

[CollectionDefinition("planning")]
public sealed class PlanningCollection : ICollectionFixture<PlanningDatabase>;

public sealed class PlanningFactAttribute : FactAttribute
{
    internal const string Missing = "Needs PostgreSQL binaries in .tools/postgres or on PATH.";

    public PlanningFactAttribute()
    {
        if (!PlanningDatabase.Available)
        {
            Skip = Missing;
        }
    }
}

public sealed class PlanningTheoryAttribute : TheoryAttribute
{
    public PlanningTheoryAttribute()
    {
        if (!PlanningDatabase.Available)
        {
            Skip = PlanningFactAttribute.Missing;
        }
    }
}
