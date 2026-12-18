using System.Security.Cryptography;
using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Automation.Common.Persistence.Extensions;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Routine;

public sealed class RoutinePersistenceTests
{
    [Fact]
    public async Task ActiveRoutineStoresAnAuthenticatedScheduleAndAPausedRecoverySnapshot()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, "machine"), key);
            var machine = new Machine(folder.FullName);
            using var vault = new Vault(TimeProvider.System);
            vault.Start(RandomNumberGenerator.GetBytes(32), 5);
            await using var provider = new ServiceCollection()
                .AddSingleton(machine)
                .AddSingleton(vault)
                .AddDbContext<AutomationDbContext>(options =>
                    options
                        .UseNpgsql(AutomationDbContext.ConfigurePostgres)
                        .AddInterceptors(new OfflineSave())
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
            var schedule = machine.Verify<Schedule>($"schedule/{id}/1", row.Definition);
            Assert.Equal(id, row.Id);
            Assert.Equal(1, row.Version);
            Assert.False(schedule.Paused);
            Assert.Equal(routine.NextUtc, schedule.NextUtc);
            Assert.Equal(routine.Name, vault.Decrypt<string>($"name/{id}/1", schedule.Name));
            var snapshot = vault.Decrypt<RoutineSnapshot>($"snapshot/{id}/1", row.Snapshot);
            Assert.Equal(routine.Name, snapshot.Name);
            Assert.True(snapshot.Paused);
            Assert.Empty(snapshot.NextUtc);
            Assert.ThrowsAny<CryptographicException>(() =>
                vault.Decrypt<RoutineSnapshot>($"snapshot/{id}/2", row.Snapshot)
            );
        }
        finally
        {
            folder.Delete(true);
        }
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
