using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

// A user's limits are exact. Many requests at the same moment can never take a count past its limit, because each create
// is counted under a lock of that user alone. Nobody else waits for it.
[Collection("planning")]
public sealed class UserLimitConcurrencyTests(PlanningDatabase database)
{
    private const int Crowd = 30;
    private static readonly CancellationToken None = CancellationToken.None;

    private static async Task<(int Created, string[] Refused)> Race(int count, Func<int, Task> create)
    {
        // Every request waits at the same gate and starts together.
        var start = new TaskCompletionSource();
        var all = Enumerable
            .Range(0, count)
            .Select(async index =>
            {
                await start.Task;
                try
                {
                    await create(index);
                    return (string?)null;
                }
                catch (ApiErrorException error)
                {
                    return error.Message;
                }
            })
            .ToArray();
        start.SetResult();
        var results = await Task.WhenAll(all.Select(task => Task.Run(() => task)));
        return (results.Count(code => code == null), [.. results.OfType<string>()]);
    }

    [PlanningFact]
    public async Task ManyTaskCreatesAtOnceNeverPassAUsersLimit()
    {
        var user = Guid.NewGuid();
        var limits = new UserLimits { Tasks = 5 };
        var harnesses = Enumerable
            .Range(0, Crowd)
            .Select(_ => new PlanningHarness(database.Source!, user, configure: s => s.AddSingleton(limits)))
            .ToArray();
        try
        {
            var (created, refused) = await Race(Crowd, index =>
                harnesses[index].Tasks.Create(new("@default", $"Task {index}", "", null, false), None)
            );
            Assert.Equal(5, created);
            Assert.All(refused, code => Assert.Equal("task_limit", code));
            Assert.Equal(Crowd - 5, refused.Length);
            await using var db = PlanningDatabase.Context(database.Source!);
            Assert.Equal(5, await db.Tasks.CountAsync(row => row.UserId == user && row.DeletedUtc == null));
        }
        finally
        {
            foreach (var harness in harnesses)
            {
                harness.Dispose();
            }
        }
    }

    [PlanningFact]
    public async Task ManyEventCreatesAtOnceNeverPassAUsersLimit()
    {
        var user = Guid.NewGuid();
        var limits = new UserLimits { Events = 4 };
        var harnesses = Enumerable
            .Range(0, Crowd)
            .Select(_ => new PlanningHarness(database.Source!, user, configure: s => s.AddSingleton(limits)))
            .ToArray();
        try
        {
            var (created, refused) = await Race(Crowd, index =>
                harnesses[index]
                    .Calendar.Create(
                        new(
                            Guid.NewGuid().ToString("N"),
                            $"Event {index}",
                            "",
                            "UTC",
                            DueDate: new DateOnly(2026, 12, 22)
                        ),
                        None
                    )
            );
            Assert.Equal(4, created);
            Assert.All(refused, code => Assert.Equal("event_limit", code));
            await using var db = PlanningDatabase.Context(database.Source!);
            Assert.Equal(4, await db.Events.CountAsync(row => row.UserId == user && row.DeletedUtc == null));
        }
        finally
        {
            foreach (var harness in harnesses)
            {
                harness.Dispose();
            }
        }
    }

    [PlanningFact]
    public async Task ManyQuestionCreatesAtOnceNeverPassAUsersLimit()
    {
        var user = Guid.NewGuid();
        var limits = new UserLimits { Questions = 6 };
        await using var services = new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IChangeLog>(new PlanningChangeLog())
            .AddSingleton<ICurrentUser>(new TestUser(user))
            .AddSingleton<IUserKeys>(TestKeys.Encrypted)
            .AddQuestionBusiness()
            .AddSingleton(limits)
            .BuildServiceProvider();
        var (created, refused) = await Race(Crowd, async index =>
        {
            using var scope = services.CreateScope();
            await scope
                .ServiceProvider.GetRequiredService<IQuestionService>()
                .Create(new($"Question {index} {Guid.NewGuid():N}?", null, []), "web", None);
        });
        Assert.Equal(6, created);
        Assert.All(refused, code => Assert.Equal("question_limit", code));
    }

    // Holds the quota lock of one user, as a create of that user would while it counts.
    private async Task<IAsyncDisposable> Hold(Guid user)
    {
        var db = PlanningDatabase.Context(database.Source!);
        var transaction = await db.Database.BeginTransactionAsync();
        await db.AcquireLock(PlanningQuota.Lock, user, None);
        return new Held(db, transaction);
    }

    private sealed class Held(
        DayByDay.Planning.Common.Persistence.DbContext.PlanningDbContext db,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction
    ) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await transaction.CommitAsync();
            await transaction.DisposeAsync();
            await db.DisposeAsync();
        }
    }

    [PlanningFact]
    public async Task OnlyTheUsersOwnLockHoldsTheirCreatesAndWithoutALimitThereIsNone()
    {
        var limits = new UserLimits { Tasks = 100, Events = 100 };
        var user = Guid.NewGuid();
        using var mine = new PlanningHarness(database.Source!, user, configure: s => s.AddSingleton(limits));
        using var other = new PlanningHarness(database.Source!, configure: s => s.AddSingleton(limits));
        using var open = new PlanningHarness(database.Source!, user, configure: s =>
            s.AddSingleton(new UserLimits { Tasks = 0, Events = 0 })
        );

        var held = await Hold(user);
        var waiting = mine.Tasks.Create(new("@default", "Waits", "", null, false), None);
        await Task.Delay(400);
        Assert.False(waiting.IsCompleted);
        // Another user goes straight through, and so does a create that has nothing to count.
        foreach (var free in new[] { other, open })
        {
            await free
                .Tasks.Create(new("@default", "Free", "", null, false), None)
                .WaitAsync(TimeSpan.FromSeconds(10));
        }
        await held.DisposeAsync();
        await waiting.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private static BackupSnapshot Empty() => Backups.Empty(DateTimeOffset.UnixEpoch);

    [PlanningFact]
    public async Task ManyArchiveSavesAtOnceNeverPassAUsersLimit()
    {
        var store = new MemoryObjectStore();
        var user = Guid.NewGuid();
        // Every request has its own scope, so each gets its own BackupFiles over the same store.
        var (created, refused) = await Race(Crowd, async _ =>
        {
            var snapshot = Empty();
            await new BackupFiles(store, TestKeys.Files, user, TimeProvider.System, 10).Save(
                snapshot,
                BackupArchive.Encode(snapshot),
                "manual",
                None
            );
        });
        Assert.Equal(10, created);
        Assert.All(refused, code => Assert.Equal("backup_limit", code));
        Assert.Equal(
            10,
            (await new BackupFiles(store, TestKeys.Files, user, TimeProvider.System, 10).List(0, 100)).Total
        );
    }

    [PlanningFact]
    public async Task ManyBackupRequestsAtOnceThroughTheGateNeverPassAUsersLimit()
    {
        var user = Guid.NewGuid();
        var store = new MemoryObjectStore();
        var gate = new BackupGate();
        var (created, refused) = await Race(Crowd, async _ =>
        {
            // The way the handler does it: one backup, upload or restore at a time for the user.
            using var lease = gate.BeginBackup(user);
            var snapshot = Empty();
            await new BackupFiles(store, TestKeys.Files, user, TimeProvider.System, 3).Save(
                snapshot,
                BackupArchive.Encode(snapshot),
                "manual",
                None
            );
        });
        Assert.InRange(created, 1, 3);
        Assert.All(refused, code => Assert.Contains(code, new[] { "backup_busy", "backup_limit" }));
        Assert.Equal(
            created,
            (await new BackupFiles(store, TestKeys.Files, user, TimeProvider.System, 3).List(0, 100)).Total
        );
    }
}
