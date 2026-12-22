using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Models.Security.Dtos.Admin;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Security.Business.Session.Admin;
using DayByDay.Security.Business.Session.Admin.Abstractions;
using DayByDay.Security.Business.Session.Admin.Service;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

// The owner's Admin settings over a disposable database: what a saved value does to the options that read it, what is
// refused, what is recorded and what the storage panel reports. Every value is synthetic.
[Collection("planning")]
public sealed class AdminTests(PlanningDatabase database)
{
    private sealed class Log : IChangeLog
    {
        public List<(string Action, string Target, FieldChange[] Changes)> Entries { get; } = [];

        public Task Record(string action, string target, params FieldChange[] changes)
        {
            Entries.Add((action, target, changes));
            return Task.CompletedTask;
        }
    }

    private sealed class Area(string name) : IStorageArea
    {
        public string Name => name;
        public int Pending { get; set; } = 3;
        public int Strays { get; set; } = 2;

        public Task<StorageAreaReport> Report(CancellationToken ct) =>
            Task.FromResult(new StorageAreaReport(name, 5, 1_000, Pending, 300, Strays));

        public Task<int> Move(CancellationToken ct)
        {
            var moved = Pending;
            Pending = 0;
            return Task.FromResult(moved);
        }

        public Task<int> Sweep(CancellationToken ct)
        {
            var removed = Strays;
            Strays = 0;
            return Task.FromResult(removed);
        }
    }

    private sealed class Server : IDisposable
    {
        private readonly ServiceProvider services;

        public Server(PlanningDatabase database, Func<string, string?>? environment = null)
        {
            Clock = new TestClock(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
            Log = new Log();
            Store = new MemoryObjectStore();
            Attachments = new Area("attachments");
            services = new ServiceCollection()
                .AddSingleton(database.Source!)
                .AddSingleton<TimeProvider>(Clock)
                .AddSingleton<ICurrentUser>(new TestUser(OwnerUser.OwnerId))
                .AddSingleton<IChangeLog>(Log)
                .AddSingleton<IObjectStore>(Store)
                .AddSingleton<IStorageArea>(Attachments)
                .AddSingleton<IStorageArea>(new Area("backups"))
                .AddSecurityPersistence()
                .AddSingleton(provider => new DatabaseVariables(
                    provider.GetRequiredService<IDbContextFactory<SecurityDbContext>>(),
                    Clock,
                    environment
                ))
                .AddSingleton<IVariables>(provider => provider.GetRequiredService<DatabaseVariables>())
                .AddSingleton(
                    new OAuthOptions
                    {
                        Issuer = "https://mcp.example.test",
                        AuthorizeBase = "https://day.example.test",
                    }
                )
                .AddMediatR(config => config.RegisterServicesFromAssemblyContaining<AdminService>())
                .AddScoped<IAdminService, AdminService>()
                .AddSingleton<AdminCounts>()
                .BuildServiceProvider();
            using var db = services
                .GetRequiredService<IDbContextFactory<SecurityDbContext>>()
                .CreateDbContext();
            // The database is shared by the tests of this collection, and variables are installation-wide.
            db.Variables.ExecuteDelete();
        }

        public TestClock Clock { get; }
        public Log Log { get; }
        public MemoryObjectStore Store { get; }
        public Area Attachments { get; }
        public IVariables Variables => services.GetRequiredService<IVariables>();
        public IAdminService Admin =>
            services.CreateScope().ServiceProvider.GetRequiredService<IAdminService>();

        public T Get<T>()
            where T : notnull => services.GetRequiredService<T>();

        public void Dispose() => services.Dispose();
    }

    private static VariableDto Find(VariablePageDto page, string name) =>
        page.Items.Single(item => item.Name == name);

    [PlanningFact]
    public async Task EveryVariableStartsFromTheBuiltInDefaultAndListsItsSource()
    {
        using var server = new Server(database);
        var page = await server.Admin.Variables(default);
        Assert.Equal(Variables.All.Select(item => item.Name), page.Items.Select(item => item.Name));
        Assert.All(page.Items, item =>
        {
            Assert.Equal("default", item.Source);
            Assert.Equal(item.Default, item.Value);
            Assert.Null(item.UpdatedUtc);
        });
        Assert.Equal("1", Find(page, "DAY_SIGNUP").Value);
        Assert.Equal("flag", Find(page, "DAY_SIGNUP").Kind);
        Assert.Equal("count", Find(page, "DAY_MAX_MEMBERS").Kind);
        Assert.Equal("address", Find(page, "DAY_SYNC_WEBHOOK").Kind);
    }

    [PlanningFact]
    public async Task ASavedValueBeatsTheEnvironmentAndResettingBringsTheEnvironmentBack()
    {
        using var server = new Server(database, name => name == "DAY_MAX_MEMBERS" ? "7" : null);
        Assert.Equal("7", server.Variables.Get("DAY_MAX_MEMBERS"));
        Assert.Equal("environment", server.Variables.Source("DAY_MAX_MEMBERS"));

        Assert.True(await server.Admin.SetVariable("DAY_MAX_MEMBERS", "12", default));
        Assert.Equal("12", server.Variables.Get("DAY_MAX_MEMBERS"));
        Assert.Equal("database", server.Variables.Source("DAY_MAX_MEMBERS"));
        var saved = Find(await server.Admin.Variables(default), "DAY_MAX_MEMBERS");
        Assert.Equal("database", saved.Source);
        Assert.Equal(server.Clock.Now, saved.UpdatedUtc);

        Assert.True(await server.Admin.ResetVariable("DAY_MAX_MEMBERS", default));
        Assert.Equal("7", server.Variables.Get("DAY_MAX_MEMBERS"));
        Assert.Equal("environment", server.Variables.Source("DAY_MAX_MEMBERS"));
        // Resetting a value that was never saved is not an error.
        Assert.True(await server.Admin.ResetVariable("DAY_MAX_MEMBERS", default));
    }

    [PlanningFact]
    public async Task ASavedValueReachesTheOptionsThatReadItAtOnce()
    {
        using var server = new Server(database);
        var users = new UserOptions(server.Variables);
        var limits = new MemberLimits(server.Variables);
        var oauth = new OAuthOptions(server.Variables);
        var sync = new SyncOptions(server.Variables);
        Assert.True(users.SignupOpen);
        Assert.Equal(25, users.MaxMembers);
        Assert.Equal(10, limits.Backups);
        Assert.True(oauth.Enabled);
        Assert.True(oauth.StaticKeyEnabled);
        Assert.True(sync.Enabled);
        Assert.Null(sync.WebhookUrl);
        Assert.Equal(TimeSpan.FromMinutes(15), sync.PollInterval);
        Assert.Equal(4, sync.Parallel);

        await server.Admin.SetVariable("DAY_SIGNUP", "0", default);
        await server.Admin.SetVariable("DAY_MAX_MEMBERS", "3", default);
        await server.Admin.SetVariable("DAY_MEMBER_BACKUPS", "2", default);
        await server.Admin.SetVariable("DAY_OAUTH", "0", default);
        await server.Admin.SetVariable("DAY_MCP_STATIC_KEY", "false", default);
        await server.Admin.SetVariable("DAY_SYNC", "0", default);
        await server.Admin.SetVariable(
            "DAY_SYNC_WEBHOOK",
            "https://sync.example.test/api/planning/sync/notify",
            default
        );
        await server.Admin.SetVariable("DAY_SYNC_POLL_MINUTES", "60", default);
        await server.Admin.SetVariable("DAY_SYNC_PARALLEL", "9", default);

        Assert.False(users.SignupOpen);
        Assert.Equal(3, users.MaxMembers);
        Assert.Equal(2, limits.Backups);
        Assert.False(oauth.Enabled);
        Assert.False(oauth.StaticKeyEnabled);
        Assert.False(sync.Enabled);
        Assert.Equal("https://sync.example.test/api/planning/sync/notify", sync.WebhookUrl);
        Assert.Equal(TimeSpan.FromMinutes(60), sync.PollInterval);
        Assert.Equal(9, sync.Parallel);

        // A value the test sets directly still wins over the variables.
        Assert.Equal(1, new MemberLimits(server.Variables) { Backups = 1 }.Backups);
    }

    [PlanningFact]
    public async Task AValueThatIsNotValidForItsVariableIsRefusedAndNothingIsSaved()
    {
        using var server = new Server(database);
        foreach (
            var (name, value) in new[]
            {
                ("DAY_SIGNUP", "maybe"),
                ("DAY_SIGNUP", ""),
                ("DAY_MAX_MEMBERS", "-1"),
                ("DAY_MAX_MEMBERS", "lots"),
                ("DAY_MAX_MEMBERS", "100001"),
                ("DAY_SYNC_PARALLEL", "0"),
                ("DAY_SYNC_PARALLEL", "33"),
                ("DAY_SYNC_POLL_MINUTES", "1441"),
                ("DAY_SYNC_WEBHOOK", "http://sync.example.test/api/planning/sync/notify"),
                ("DAY_SYNC_WEBHOOK", "https://sync.example.test/elsewhere"),
                ("DAY_SYNC_WEBHOOK", "https://user:secret@sync.example.test/api/planning/sync/notify"),
                ("DAY_SYNC_WEBHOOK", "https://sync.example.test/api/planning/sync/notify?token=1"),
                ("DAY_SYNC_WEBHOOK", "not a url"),
            }
        )
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                server.Admin.SetVariable(name, value, default)
            );
            Assert.Equal(422, error.Status);
            Assert.Equal("variable_invalid", error.Message);
        }
        var unknown = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Admin.SetVariable("DAY_STORAGE_SECRET_KEY", "x", default)
        );
        Assert.Equal(404, unknown.Status);
        await Assert.ThrowsAsync<ApiErrorException>(() => server.Admin.ResetVariable("PATH", default));
        Assert.All((await server.Admin.Variables(default)).Items, item =>
            Assert.Equal("default", item.Source)
        );
        Assert.Empty(server.Log.Entries);
    }

    [PlanningFact]
    public async Task ZeroRemovesALimitAndTheFlagsAcceptWordsAndDigits()
    {
        using var server = new Server(database);
        await server.Admin.SetVariable("DAY_MAX_MEMBERS", "0", default);
        await server.Admin.SetVariable("DAY_SIGNUP", "TRUE", default);
        await server.Admin.SetVariable("DAY_SYNC_WEBHOOK", "", default);
        var page = await server.Admin.Variables(default);
        Assert.Equal("0", Find(page, "DAY_MAX_MEMBERS").Value);
        Assert.Equal("1", Find(page, "DAY_SIGNUP").Value);
        Assert.Equal("", Find(page, "DAY_SYNC_WEBHOOK").Value);
    }

    [PlanningFact]
    public async Task ASavedValueThatLaterBecomesInvalidIsIgnoredNotTrusted()
    {
        using var server = new Server(database);
        await server.Admin.SetVariable("DAY_MAX_MEMBERS", "9", default);
        await using (var db = await server.Get<IDbContextFactory<SecurityDbContext>>().CreateDbContextAsync())
        {
            await db.Variables.ExecuteUpdateAsync(set => set.SetProperty(row => row.Value, "oops"));
        }
        server.Get<DatabaseVariables>().Invalidate();
        Assert.Equal("25", server.Variables.Get("DAY_MAX_MEMBERS"));
        Assert.Equal("default", server.Variables.Source("DAY_MAX_MEMBERS"));
    }

    [PlanningFact]
    public async Task ChangesAreRecordedForTheOwnerWithoutAnythingSecret()
    {
        using var server = new Server(database);
        await server.Admin.SetVariable("DAY_MEMBER_TASKS", "500", default);
        await server.Admin.SetVariable("DAY_MEMBER_TASKS", "800", default);
        await server.Admin.ResetVariable("DAY_MEMBER_TASKS", default);
        // Nothing changes when nothing was saved.
        await server.Admin.ResetVariable("DAY_MEMBER_TASKS", default);

        Assert.Equal(
            ["variable_set", "variable_set", "variable_reset"],
            server.Log.Entries.Select(entry => entry.Action)
        );
        Assert.All(server.Log.Entries, entry => Assert.Equal("variable=DAY_MEMBER_TASKS", entry.Target));
        var changes = server.Log.Entries.Select(entry => entry.Changes.Single()).ToArray();
        Assert.Equal(("20000", "500"), (changes[0].Before, changes[0].After));
        Assert.Equal(("500", "800"), (changes[1].Before, changes[1].After));
        Assert.Equal(("800", "20000"), (changes[2].Before, changes[2].After));
    }

    [PlanningFact]
    public async Task ASavedValueIsReadByAnotherProcessWithinTheFreshnessWindow()
    {
        using var server = new Server(database);
        var other = new DatabaseVariables(
            server.Get<IDbContextFactory<SecurityDbContext>>(),
            server.Clock,
            _ => null
        );
        Assert.Equal("25", other.Get("DAY_MAX_MEMBERS"));
        await server.Admin.SetVariable("DAY_MAX_MEMBERS", "4", default);
        // The other reader has not looked again yet.
        Assert.Equal("25", other.Get("DAY_MAX_MEMBERS"));
        server.Clock.Advance(DatabaseVariables.Fresh + TimeSpan.FromSeconds(1));
        Assert.Equal("4", other.Get("DAY_MAX_MEMBERS"));
    }

    [PlanningFact]
    public async Task TheOverviewCountsMembersAndShowsWhatTheHostIsSetTo()
    {
        using var server = new Server(database);
        await server.Admin.SetVariable("DAY_SIGNUP", "0", default);
        var overview = await server.Admin.Overview(default);
        Assert.False(overview.SignupOpen);
        Assert.True(overview.OAuthEnabled);
        Assert.True(overview.StaticKeyEnabled);
        Assert.True(overview.SyncEnabled);
        Assert.Equal(1, overview.SavedVariables);
        Assert.Equal("https://day.example.test", overview.Deployment.WebOrigin);
        Assert.Equal("https://mcp.example.test", overview.Deployment.McpOrigin);
        Assert.Equal("memory", overview.Storage.Provider);
        Assert.True(overview.Storage.Reachable);
        Assert.Equal(["attachments", "backups"], overview.Storage.Areas.Select(area => area.Name));
    }

    [PlanningFact]
    public async Task TheStoragePanelReportsEachAreaAndMoveAndSweepAreExplicitOwnerActions()
    {
        using var server = new Server(database);
        var storage = await server.Admin.Storage(default);
        var attachments = storage.Areas.Single(area => area.Name == "attachments");
        Assert.Equal(
            (5, 1_000L, 3, 300L, 2),
            (
                attachments.Objects,
                attachments.Bytes,
                attachments.Pending,
                attachments.PendingBytes,
                attachments.Unreferenced
            )
        );

        Assert.True(await server.Admin.MoveStorage("attachments", default));
        Assert.True(await server.Admin.SweepStorage("attachments", default));
        attachments = (await server.Admin.Storage(default)).Areas.Single(area => area.Name == "attachments");
        Assert.Equal((0, 0), (attachments.Pending, attachments.Unreferenced));
        Assert.Equal(["storage_move", "storage_sweep"], server.Log.Entries.Select(entry => entry.Action));
        Assert.Equal("3", server.Log.Entries[0].Changes.Single().After);
        Assert.Equal("2", server.Log.Entries[1].Changes.Single().After);

        var missing = await Assert.ThrowsAsync<ApiErrorException>(() =>
            server.Admin.MoveStorage("mail", default)
        );
        Assert.Equal(404, missing.Status);
        await Assert.ThrowsAsync<ApiErrorException>(() => server.Admin.SweepStorage("mail", default));
    }

    [PlanningFact]
    public async Task AStoreThatDoesNotAnswerIsShownAsUnreachableAndNeverHidesTheAreas()
    {
        using var server = new Server(database);
        server.Store.Down = true;
        var storage = await server.Admin.Storage(default);
        Assert.False(storage.Reachable);
        Assert.Equal("unreachable", storage.Problem);
        Assert.Equal(2, storage.Areas.Length);
    }
}
