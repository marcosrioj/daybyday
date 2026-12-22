using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Extensions;
using DayByDay.Security.Common.Domain;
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
