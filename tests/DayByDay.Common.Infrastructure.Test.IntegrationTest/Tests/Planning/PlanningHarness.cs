using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Commands.CopyProviderRecords;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Planning.Business.TaskItem.Queries.GetSyncDue;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Extensions;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

internal sealed class TestUser(Guid id) : ICurrentUser
{
    public Guid UserId { get; set; } = id;
    public string? Agent { get; init; }
}

// One user's access to a provider: connected while there is a token.
internal sealed class FakePlanningCredentials(string? token = "fixture") : IPlanningCredentials
{
    public string? Token { get; set; } = token;

    public string? Account(string provider) => Token == null ? null : "account-1";

    public ValueTask<string?> GetAccessToken(string provider, CancellationToken ct) =>
        ValueTask.FromResult(Token);
}

internal sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan span) => Now += span;
}

// The planning services over a real database for one synthetic user.
internal sealed class PlanningHarness : IDisposable
{
    private readonly ServiceProvider services;

    public PlanningHarness(
        NpgsqlDataSource source,
        Guid? user = null,
        DateTimeOffset? now = null,
        Action<IServiceCollection>? configure = null
    )
    {
        User = new(user ?? Guid.NewGuid());
        Clock = new(now ?? new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
        Log = new();
        Store = new MemoryObjectStore(Clock);
        var collection = new ServiceCollection()
            .AddSingleton(source)
            .AddSingleton<IObjectStore>(Store)
            .AddSingleton<ICurrentUser>(User)
            .AddSingleton<TimeProvider>(Clock)
            .AddSingleton<IChangeLog>(Log)
            .AddTaskItemBusiness();
        configure?.Invoke(collection);
        services = collection.BuildServiceProvider();
        Scope = services.CreateScope();
    }

    public MemoryObjectStore Store { get; }
    public TestUser User { get; }
    public TestClock Clock { get; }
    public PlanningChangeLog Log { get; }
    public IServiceScope Scope { get; }

    public ITasksService Tasks => Scope.ServiceProvider.GetRequiredService<ITasksService>();
    public ITaskPatchService Patches => Scope.ServiceProvider.GetRequiredService<ITaskPatchService>();
    public ICalendarService Calendar => Scope.ServiceProvider.GetRequiredService<ICalendarService>();
    public IPlanningSyncService Sync => Scope.ServiceProvider.GetRequiredService<IPlanningSyncService>();

    // A run the user asks for, so it reads every connected provider whether it is due or not.
    public async Task<SyncReportDto> RunSync() => (await Sync.Run(false, default))!;

    public Task<bool> SyncDue() => Get<ISender>().Send(new GetSyncDueQuery());

    public async Task<SyncConflictDto[]> SyncConflicts() => (await Sync.Conflicts(default)).Conflicts;

    // The copy that an import and a sync share, from a provider that was already read.
    public Task<ImportReportDto> Copy(
        IPlanningProvider provider,
        ImportData data,
        bool dryRun,
        CancellationToken ct,
        ImportMode mode = ImportMode.Manual
    ) => Get<ISender>().Send(new CopyProviderRecordsCommand(provider, data, dryRun, mode), ct);

    public T Get<T>()
        where T : notnull => Scope.ServiceProvider.GetRequiredService<T>();

    public PlanningDbContext Db() =>
        PlanningDatabase.Context(services.GetRequiredService<NpgsqlDataSource>());

    public void Dispose()
    {
        Scope.Dispose();
        services.Dispose();
    }
}
