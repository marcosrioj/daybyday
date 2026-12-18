using System.Data;
using DayByDay.Automation.Business.Routine.Abstractions;
using DayByDay.Automation.Business.Routine.Extensions;
using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Business.Run.Extensions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Automation.Dtos.Routine;
using DayByDay.Planning.Business.TaskItem.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Routine;

public sealed class RoutineCommandQueryTests
{
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
    }

    private static ServiceProvider BuildProvider() =>
        new ServiceCollection()
            .AddSingleton<TimeProvider, Clock>()
            .AddSingleton(_ =>
                NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=fixture;Username=fixture")
            )
            .AddTaskItemBusiness()
            .AddRoutineBusiness()
            .AddRunBusiness()
            .BuildServiceProvider(validateScopes: true);

    [Fact]
    public async Task PreviewUsesTheClockWithoutOpeningAConnectionOrInitializingTemplates()
    {
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IRoutineService>();

        var dates = await service.Preview(new("0 8 * * *", "UTC"), default);
        Assert.Equal(5, dates.Length);
        Assert.Equal(DateTimeOffset.UnixEpoch.AddHours(8), dates[0]);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            service.Preview(new("invalid", "UTC"), default)
        );
        Assert.Equal("bad_schedule", error.Message);
        Assert.Equal(
            ConnectionState.Closed,
            scope.ServiceProvider.GetRequiredService<NpgsqlConnection>().State
        );
    }

    [Fact]
    public async Task InvalidWritesFailBeforeAnyDatabaseAccess()
    {
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var routines = scope.ServiceProvider.GetRequiredService<IRoutineService>();
        var runs = scope.ServiceProvider.GetRequiredService<IRunService>();
        var id = Guid.NewGuid();
        var create = await Assert.ThrowsAsync<ApiErrorException>(() =>
            routines.Create(new(id, 0, "unknown", "test", "0 8 * * *", "UTC", true, []), default)
        );
        var update = await Assert.ThrowsAsync<ApiErrorException>(() =>
            routines.Update(
                id,
                new(Guid.NewGuid(), 1, "review", "test", "0 8 * * *", "UTC", true, []),
                default
            )
        );
        var run = await Assert.ThrowsAsync<ApiErrorException>(() =>
            runs.Request(id, new(Guid.Empty, false), default)
        );

        Assert.Equal("invalid_routine", create.Message);
        Assert.Equal(409, update.Status);
        Assert.Equal("invalid_id", run.Message);
        Assert.Equal(
            ConnectionState.Closed,
            scope.ServiceProvider.GetRequiredService<NpgsqlConnection>().State
        );
    }
}
