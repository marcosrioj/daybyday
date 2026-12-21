using DayByDay.Api.Host.Sync;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Operations.Business.Backup.Persistence;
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
    private sealed class Service : IPlanningSyncService
    {
        public List<bool> Runs { get; } = [];
        public List<Guid?> Acting { get; } = [];
        public ApiErrorException? Failure { get; set; }

        public Task<SyncRunDto?> Run(bool onlyIfDue, CancellationToken ct)
        {
            Runs.Add(onlyIfDue);
            return Failure != null ? throw Failure : Task.FromResult<SyncRunDto?>(null);
        }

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

    private static (SyncWorker Worker, Service Service, BackupGate Gate) Make(
        bool enabled = true,
        params Guid[] members
    )
    {
        var service = new Service();
        var provider = new ServiceCollection()
            .AddScoped<ActingUser>()
            .AddSingleton<IGoogleGrantVault>(new Vault(members))
            .AddScoped<IPlanningSyncService>(scope =>
            {
                service.Acting.Add(scope.GetRequiredService<ActingUser>().Id);
                return service;
            })
            .BuildServiceProvider();
        var gate = new BackupGate();
        return (
            new SyncWorker(
                provider.GetRequiredService<IServiceScopeFactory>(),
                gate,
                new SyncOptions { Enabled = enabled },
                NullLogger<SyncWorker>.Instance
            ),
            service,
            gate
        );
    }

    [Fact]
    public async Task ATickAsksForARunThatIsDueAndWaitsWhileARestoreRuns()
    {
        var (worker, service, gate) = Make();
        await worker.Once(default);
        Assert.Equal([true], service.Runs);

        using (gate.BeginBackup(restore: true))
        {
            await worker.Once(default);
        }
        Assert.Equal([true], service.Runs);

        await worker.Once(default);
        Assert.Equal([true, true], service.Runs);
    }

    [Fact]
    public async Task EachMemberWithGoogleIsSyncedAsThemselvesAndOneFailureDoesNotStopTheRest()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var (worker, service, _) = Make(true, first, second);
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
    public async Task ARunHoldsTheGateSoARestoreCannotStartUnderIt()
    {
        var (worker, service, gate) = Make();
        // A restore asks for the gate while no request is open, so it is allowed; with a lease it is refused.
        using (gate.EnterRequest())
        {
            var busy = Assert.Throws<ApiErrorException>(() => gate.BeginBackup(restore: true));
            Assert.Equal("backup_busy", busy.Message);
        }
        await worker.Once(default);
        Assert.Single(service.Runs);
        gate.BeginBackup(restore: true).Dispose();
    }

    [Fact]
    public async Task AFailedRunNeverEscapesTheWorker()
    {
        var (worker, service, _) = Make();
        service.Failure = new("google_reconnect", 503);
        await worker.Once(default);
        Assert.Single(service.Runs);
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
