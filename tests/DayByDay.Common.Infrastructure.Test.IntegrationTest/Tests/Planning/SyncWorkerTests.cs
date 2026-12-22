using DayByDay.Api.Host.Sync;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Planning.Business.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

public sealed class SyncWorkerTests
{
    // The service every scope gets. It is shared, so it keeps its books under a lock, and each scope is bound to the
    // user it acts for.
    private sealed class Service : IPlanningSyncService
    {
        private readonly Lock sync = new();
        private int running;

        public List<bool> Runs { get; } = [];
        public List<Guid?> Acting { get; } = [];
        public List<Guid?> Started { get; } = [];
        public ApiErrorException? Failure { get; set; }
        public Dictionary<Guid, Exception> Failures { get; } = [];
        public Func<Guid?, CancellationToken, Task>? Hold { get; set; }
        public int Peak { get; private set; }

        public async Task<SyncRunDto?> RunAs(Guid? user, bool onlyIfDue, CancellationToken ct)
        {
            lock (sync)
            {
                Runs.Add(onlyIfDue);
                Started.Add(user);
                Peak = Math.Max(Peak, ++running);
            }
            try
            {
                if (Hold != null)
                {
                    await Hold(user, ct);
                }
                if (user is { } member && Failures.TryGetValue(member, out var failure))
                {
                    throw failure;
                }
                return Failure != null ? throw Failure : null;
            }
            finally
            {
                lock (sync)
                {
                    running--;
                }
            }
        }

        public void Acted(Guid? user)
        {
            lock (sync)
            {
                Acting.Add(user);
            }
        }

        public Task<SyncRunDto?> Run(bool onlyIfDue, CancellationToken ct) => RunAs(null, onlyIfDue, ct);

        public Task<ImportReportDto> Import(bool dryRun, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<SyncStatusDto> Status(CancellationToken ct) => throw new NotSupportedException();

        public Task<SyncConflictPageDto> Conflicts(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> Resolve(string kind, string id, string keep, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> Notify(Guid channelId, string token, string state, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class ForUser(Service service, Guid? user) : IPlanningSyncService
    {
        public Task<SyncRunDto?> Run(bool onlyIfDue, CancellationToken ct) =>
            service.RunAs(user, onlyIfDue, ct);

        public Task<ImportReportDto> Import(bool dryRun, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<SyncStatusDto> Status(CancellationToken ct) => throw new NotSupportedException();

        public Task<SyncConflictPageDto> Conflicts(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> Resolve(string kind, string id, string keep, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> Notify(Guid channelId, string token, string state, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class Vault(params Guid[] users) : IGoogleGrantVault
    {
        public GoogleCalendarGrant? Peek(Guid userId) => null;

        public Task<GoogleCalendarGrant?> Get(Guid userId, CancellationToken ct) =>
            Task.FromResult<GoogleCalendarGrant?>(null);

        public Task Save(Guid userId, GoogleCalendarGrant grant, CancellationToken ct) => Task.CompletedTask;

        public Task<bool> Remove(Guid userId, CancellationToken ct) => Task.FromResult(false);

        public Task<Guid[]> Users(CancellationToken ct) => Task.FromResult(users);
    }

    // Parallel is 1 unless a test says otherwise, so the order is the one the worker always had.
    private static (SyncWorker Worker, Service Service, BackupGate Gate) Make(
        bool enabled = true,
        int parallel = 1,
        params Guid[] members
    )
    {
        var service = new Service();
        var provider = new ServiceCollection()
            .AddScoped<ActingUser>()
            .AddSingleton<IGoogleGrantVault>(new Vault(members))
            .AddScoped<IPlanningSyncService>(scope =>
            {
                var acting = scope.GetRequiredService<ActingUser>().Id;
                service.Acted(acting);
                return new ForUser(service, acting);
            })
            .BuildServiceProvider();
        var gate = new BackupGate(TimeSpan.FromMilliseconds(400));
        return (
            new SyncWorker(
                provider.GetRequiredService<IServiceScopeFactory>(),
                gate,
                new SyncOptions { Enabled = enabled, Parallel = parallel },
                NullLogger<SyncWorker>.Instance
            ),
            service,
            gate
        );
    }

    [Fact]
    public async Task ATickAsksForARunThatIsDueAndWaitsWhileTheOwnerIsBeingRestored()
    {
        var (worker, service, gate) = Make();
        await worker.Once(default);
        Assert.Equal([true], service.Runs);

        using (await gate.BeginRestore(OwnerUser.OwnerId, default))
        {
            await worker.Once(default);
        }
        Assert.Equal([true], service.Runs);

        await worker.Once(default);
        Assert.Equal([true, true], service.Runs);
    }

    [Fact]
    public async Task ARestoreOfOneMemberLeavesTheOwnerAndTheOtherMembersSyncing()
    {
        var restored = Guid.NewGuid();
        var other = Guid.NewGuid();
        var (worker, service, gate) = Make(true, 1, restored, other);
        using (await gate.BeginRestore(restored, default))
        {
            await worker.Once(default);
        }
        Assert.Equal([null, other], service.Started);

        service.Started.Clear();
        using (await gate.BeginRestore(OwnerUser.OwnerId, default))
        {
            await worker.Once(default);
        }
        // The owner's restore pauses only the owner. Both members still sync.
        Assert.Equal([restored, other], service.Started);
    }

    [Fact]
    public async Task ARunStopsWhenARestoreOfThatUserBeginsAndTheOthersKeepGoing()
    {
        var restored = Guid.NewGuid();
        var other = Guid.NewGuid();
        var (worker, service, gate) = Make(true, 3, restored, other);
        var release = new TaskCompletionSource();
        var stopped = new TaskCompletionSource();
        service.Hold = async (user, ct) =>
        {
            if (user == restored)
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, ct);
                }
                catch (OperationCanceledException)
                {
                    stopped.SetResult();
                    throw;
                }
            }
            await release.Task;
        };

        var round = worker.Once(default);
        await Until(() => service.Started.Count == 3);

        // The restore cancels only the restored member's run, waits for it to end and then proceeds.
        using var restore = await gate.BeginRestore(restored, default);
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(round.IsCompleted);
        // The owner and the other member are still inside their runs, so the round has not ended.
        Assert.Equal(3, service.Started.Count);

        release.SetResult();
        await round;
        Assert.Contains(null, service.Started);
        Assert.Contains(other, service.Started);
    }

    [Fact]
    public async Task ARestoreWaitsForTheRunOfItsUserAndIsRefusedWhenItDoesNotEnd()
    {
        var (worker, service, gate) = Make();
        var release = new TaskCompletionSource();
        // A run that ignores the pause, so the restore has to give up instead of crossing it.
        service.Hold = (_, _) => release.Task;
        var round = worker.Once(default);
        await Until(() => service.Started.Count == 1);

        var busy = await Assert.ThrowsAsync<ApiErrorException>(() =>
            gate.BeginRestore(OwnerUser.OwnerId, default)
        );
        Assert.Equal(409, busy.Status);
        Assert.Equal("backup_busy", busy.Message);

        release.SetResult();
        await round;
        // The refused restore left nothing marked, so the next one goes through.
        (await gate.BeginRestore(OwnerUser.OwnerId, default)).Dispose();
    }

    [Fact]
    public async Task EachMemberWithGoogleIsSyncedAsThemselvesAndOneFailureDoesNotStopTheRest()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var (worker, service, _) = Make(true, 1, first, second);
        await worker.Once(default);
        // The owner runs with no acting user, then each member runs as that member.
        Assert.Equal([null, first, second], service.Acting);

        service.Failure = new ApiErrorException("google_reconnect", 503);
        service.Acting.Clear();
        await worker.Once(default);
        // A failing owner grant is logged and the members still run.
        Assert.Equal([null, first, second], service.Acting);
    }

    [Fact]
    public async Task ARunLeavesTheGateWhenItEndsSoARestoreCanStartAfterIt()
    {
        var (worker, service, gate) = Make();
        await worker.Once(default);
        Assert.Single(service.Runs);
        (await gate.BeginRestore(OwnerUser.OwnerId, default)).Dispose();
    }

    [Fact]
    public async Task AFailedRunNeverEscapesTheWorker()
    {
        var (worker, service, _) = Make();
        service.Failure = new("google_reconnect", 503);
        await worker.Once(default);
        Assert.Single(service.Runs);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var wait = 0; wait < 200 && !condition(); wait++)
        {
            await Task.Delay(25);
        }
        Assert.True(condition());
    }

    [Fact]
    public async Task SeveralUsersAreSyncedAtTheSameTimeButNeverMoreThanTheLimit()
    {
        var members = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        var (worker, service, _) = Make(true, 3, members);
        var release = new TaskCompletionSource();
        service.Hold = (_, _) => release.Task;

        var round = worker.Once(default);
        // Three of the five users are running. The other two wait for a place.
        await Until(() => service.Peak == 3);
        await Task.Delay(150);
        Assert.Equal(3, service.Peak);
        Assert.Equal(3, service.Started.Count);

        release.SetResult();
        await round;
        Assert.Equal(5, service.Started.Count);
        Assert.Equal(3, service.Peak);
        Assert.Equal(members.Order(), service.Started.OfType<Guid>().Order());
        Assert.Contains(null, service.Started);
    }

    [Fact]
    public async Task AParallelOfOneSyncsOneUserAtATimeOwnerFirst()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var (worker, service, _) = Make(true, 1, first, second);
        service.Hold = (_, _) => Task.Delay(30);

        await worker.Once(default);
        Assert.Equal(1, service.Peak);
        Assert.Equal([null, first, second], service.Started);
    }

    [Fact]
    public async Task AFailingUserNeverStopsTheOthersWhileSeveralRunAtOnce()
    {
        var members = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
        var (worker, service, _) = Make(true, 4, members);
        service.Failure = null;
        service.Failures[members[0]] = new ApiErrorException("google_reconnect", 503);
        service.Failures[members[1]] = new InvalidOperationException("unexpected");
        service.Hold = (_, _) => Task.Delay(20);

        await worker.Once(default);
        // Every user was asked, whatever happened to the others.
        Assert.Equal(6, service.Started.Count);
        Assert.Equal(members.Order(), service.Started.OfType<Guid>().Order());
        Assert.Contains(null, service.Started);
    }

    [Fact]
    public async Task ACancelledRoundStopsWithoutStartingMoreUsers()
    {
        var members = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var (worker, service, _) = Make(true, 1, members);
        using var stop = new CancellationTokenSource();
        service.Hold = (_, _) =>
        {
            stop.Cancel();
            return Task.CompletedTask;
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker.Once(stop.Token));
        Assert.Single(service.Started);
    }

    [Theory]
    [InlineData(null, 4)]
    [InlineData("", 4)]
    [InlineData("abc", 4)]
    [InlineData("1", 1)]
    [InlineData("0", 1)]
    [InlineData("-3", 1)]
    [InlineData("8", 8)]
    [InlineData("999", 32)]
    public void TheNumberOfUsersSyncedAtOnceComesFromTheEnvironmentAndIsBounded(string? value, int expected)
    {
        var options = new SyncOptions(
            new EnvironmentVariables(name => name == "DAY_SYNC_PARALLEL" ? value : null)
        );
        Assert.Equal(expected, options.Parallel);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("0", false)]
    [InlineData("false", false)]
    [InlineData("False", false)]
    [InlineData("1", true)]
    [InlineData("whatever", true)]
    public void TheSyncIsOnUnlessTheEnvironmentTurnsItOff(string? value, bool enabled)
    {
        var options = new SyncOptions(new EnvironmentVariables(name => name == "DAY_SYNC" ? value : null));
        Assert.Equal(enabled, options.Enabled);
        Assert.Null(options.WebhookUrl);
    }

    [Theory]
    [InlineData("https://sync.example.test/api/planning/sync/notify", true)]
    [InlineData("http://sync.example.test/api/planning/sync/notify", false)]
    [InlineData("https://sync.example.test/elsewhere", false)]
    [InlineData("https://sync.example.test/api/planning/sync/notify?x=1", false)]
    public void OnlyAnHttpsAddressOfTheNotificationRouteIsAcceptedFromTheEnvironment(
        string value,
        bool accepted
    )
    {
        var options = new SyncOptions(
            new EnvironmentVariables(name => name == "DAY_SYNC_WEBHOOK" ? value : null)
        );
        Assert.Equal(accepted ? value : null, options.WebhookUrl);
        Assert.Equal(SyncPush.Path, Variables.Find("DAY_SYNC_WEBHOOK")!.RequiredPath);
    }

    [Fact]
    public async Task TheOwnerCanTurnTheSyncOnAndOffWhileTheWorkerRuns()
    {
        var on = true;
        var service = new Service();
        var provider = new ServiceCollection()
            .AddScoped<ActingUser>()
            .AddSingleton<IGoogleGrantVault>(new Vault())
            .AddScoped<IPlanningSyncService>(scope =>
            {
                var acting = scope.GetRequiredService<ActingUser>().Id;
                service.Acted(acting);
                return new ForUser(service, acting);
            })
            .BuildServiceProvider();
        var worker = new SyncWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new BackupGate(TimeSpan.FromMilliseconds(400)),
            new SyncOptions(new EnvironmentVariables(name => name == "DAY_SYNC" ? (on ? "1" : "0") : null)),
            NullLogger<SyncWorker>.Instance
        );
        await worker.Once(default);
        Assert.Single(service.Runs);
        on = false;
        await worker.Once(default);
        Assert.Single(service.Runs);
        on = true;
        await worker.Once(default);
        Assert.Equal(2, service.Runs.Count);
    }

    [Fact]
    public async Task ASyncThatIsTurnedOffStartsNothing()
    {
        var (worker, service, _) = Make(enabled: false);
        await worker.StartAsync(default);
        await Task.Delay(50);
        await worker.StopAsync(default);
        Assert.Empty(service.Runs);
    }
}
