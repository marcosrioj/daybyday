using System.Text.Json;
using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Automation.Common.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Routine;

public sealed class RoutinePersistenceTests
{
    [Fact]
    public async Task ActiveRoutineKeepsTheNameAndNextOccurrenceAsReadableJson()
    {
        await using var provider = new ServiceCollection()
            .AddDbContext<AutomationDbContext>(options =>
                options.UseNpgsql(AutomationDbContext.ConfigurePostgres).AddInterceptors(new OfflineSave())
            )
            .AddAutomationPersistence()
            .BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRoutineRepository>();
        var db = scope.ServiceProvider.GetRequiredService<AutomationDbContext>();
        var id = Guid.NewGuid();
        var routine = RoutineRules.Prepare(
            id,
            0,
            "plan",
            "Daily plan",
            "0 8 * * *",
            "UTC",
            false,
            DateTimeOffset.UnixEpoch
        );

        await repository.Insert(routine, default);

        var row = Assert.Single(db.Routines.Local);
        var schedule = JsonSerializer.Deserialize<RoutineDefinition>(row.Definition);
        Assert.Equal(routine, schedule);
        Assert.Equal(routine.Id, row.Id);
        Assert.Equal(1, row.Version);
    }

    private sealed class OfflineSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
    }
}
