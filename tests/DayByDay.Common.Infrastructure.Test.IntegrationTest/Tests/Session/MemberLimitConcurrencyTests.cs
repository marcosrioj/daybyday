using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.GoogleTask;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Session;

// A member's limits are exact. Many requests at the same moment can never take a count past its limit, because each
// create is counted under a lock of that member alone. Other members and the owner do not wait for it.
[Collection("planning")]
public sealed class MemberLimitConcurrencyTests(PlanningDatabase database) : IDisposable
{
    private const int Crowd = 30;
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(folder, true);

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
    public async Task ManyTaskCreatesAtOnceNeverPassAMembersLimit()
    {
        var user = Guid.NewGuid();
        var limits = new MemberLimits { Tasks = 5 };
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
    public async Task ManyEventCreatesAtOnceNeverPassAMembersLimit()
    {
        var user = Guid.NewGuid();
        var limits = new MemberLimits { Events = 4 };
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
    public async Task ManyQuestionCreatesAtOnceNeverPassAMembersLimit()
    {
        var user = Guid.NewGuid();
        var limits = new MemberLimits { Questions = 6 };
        await using var services = new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IChangeLog>(new PlanningChangeLog())
            .AddSingleton<ICurrentUser>(new TestUser(user))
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

    [PlanningFact]
    public async Task TheOwnerIsNeverLimitedAndManyAtOnceAllSucceed()
    {
        var limits = new MemberLimits { Tasks = 2, Events = 2 };
        var harnesses = Enumerable
            .Range(0, 12)
            .Select(_ => new PlanningHarness(database.Source!, OwnerUser.OwnerId, configure: s =>
                s.AddSingleton(limits)
            ))
            .ToArray();
        try
        {
            var (created, refused) = await Race(harnesses.Length, index =>
                harnesses[index].Tasks.Create(new("@default", $"Owner {index}", "", null, false), None)
            );
            Assert.Equal(harnesses.Length, created);
            Assert.Empty(refused);
        }
        finally
        {
            foreach (var harness in harnesses)
            {
                harness.Dispose();
            }
        }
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
    public async Task OnlyTheMembersOwnLockHoldsTheirCreatesAndTheOwnerPaysNoLock()
    {
        var limits = new MemberLimits { Tasks = 100, Events = 100 };
        var member = Guid.NewGuid();
        using var mine = new PlanningHarness(database.Source!, member, configure: s =>
            s.AddSingleton(limits)
        );
        using var other = new PlanningHarness(database.Source!, configure: s => s.AddSingleton(limits));
        using var owner = new PlanningHarness(database.Source!, OwnerUser.OwnerId, configure: s =>
            s.AddSingleton(limits)
        );

        var held = await Hold(member);
        var waiting = mine.Tasks.Create(new("@default", "Waits", "", null, false), None);
        await Task.Delay(400);
        Assert.False(waiting.IsCompleted);
        // Another member and the owner go straight through.
        await other
            .Tasks.Create(new("@default", "Free", "", null, false), None)
            .WaitAsync(TimeSpan.FromSeconds(10));
        var ownerHeld = await Hold(OwnerUser.OwnerId);
        await owner
            .Tasks.Create(new("@default", "Never waits", "", null, false), None)
            .WaitAsync(TimeSpan.FromSeconds(10));
        await ownerHeld.DisposeAsync();

        await held.DisposeAsync();
        await waiting.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private static BackupSnapshot Empty() => new(DateTimeOffset.UnixEpoch, [], [], [], []);

    [PlanningFact]
    public async Task ManyArchiveSavesAtOnceNeverPassAMembersLimit()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var root = Path.Combine(folder, "member");
        Directory.CreateDirectory(
            root,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
        // Every request has its own scope, so each gets its own BackupFiles over the same folder.
        var (created, refused) = await Race(Crowd, async _ =>
        {
            var snapshot = Empty();
            await new BackupFiles(root, TimeProvider.System, 10, true).Save(
                snapshot,
                BackupArchive.Encode(snapshot),
                "manual",
                None
            );
        });
        Assert.Equal(10, created);
        Assert.All(refused, code => Assert.Equal("backup_limit", code));
        Assert.Equal(10, new BackupFiles(root, TimeProvider.System, 10, true).List(0, 100).Total);
    }

    [PlanningFact]
    public async Task ManyBackupRequestsAtOnceThroughTheGateNeverPassAMembersLimit()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var member = Guid.NewGuid();
        var root = Path.Combine(folder, "gated");
        Directory.CreateDirectory(
            root,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
        var gate = new BackupGate();
        var (created, refused) = await Race(Crowd, async _ =>
        {
            // The way the handler does it: one backup, upload or restore at a time for the user.
            using var lease = gate.BeginBackup(member);
            var snapshot = Empty();
            await new BackupFiles(root, TimeProvider.System, 3, true).Save(
                snapshot,
                BackupArchive.Encode(snapshot),
                "manual",
                None
            );
        });
        Assert.InRange(created, 1, 3);
        Assert.All(refused, code => Assert.Contains(code, new[] { "backup_busy", "backup_limit" }));
        Assert.Equal(created, new BackupFiles(root, TimeProvider.System, 3, true).List(0, 100).Total);
    }
}
