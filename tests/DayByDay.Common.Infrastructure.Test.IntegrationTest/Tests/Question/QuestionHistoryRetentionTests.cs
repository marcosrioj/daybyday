using System.Data.Common;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Knowledge.Common.Persistence.Retention;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Question;

// A member's question history is trimmed after 180 days, as record history is. The owner's never is.
[Collection("planning")]
public sealed class QuestionHistoryRetentionTests(PlanningDatabase database) : IDisposable
{
    private readonly TestClock clock = new(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
    private readonly TestUser user = new(Guid.NewGuid());
    private ServiceProvider? services;

    public void Dispose() => services?.Dispose();

    private ServiceProvider Services() =>
        services ??= new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<ICurrentUser>(user)
            .AddSingleton<DayByDay.Common.Infrastructure.Telemetry.IChangeLog, Log>()
            .AddQuestionBusiness()
            .BuildServiceProvider();

    private sealed class Log : DayByDay.Common.Infrastructure.Telemetry.IChangeLog
    {
        public Task Record(
            string action,
            string target,
            params DayByDay.Common.Infrastructure.Telemetry.FieldChange[] changes
        ) => Task.CompletedTask;
    }

    // One call acts for one user. A scope per call keeps the user filter of the context right.
    private async Task<T> As<T>(Guid who, Func<IServiceProvider, Task<T>> action)
    {
        user.UserId = who;
        using var scope = Services().CreateScope();
        return await action(scope.ServiceProvider);
    }

    private Task<Guid> Create(Guid who, string title) =>
        As(who, provider =>
            provider
                .GetRequiredService<IQuestionService>()
                .Create(new(title + " " + Guid.NewGuid().ToString("N"), "An answer.", []), "web", default)
        );

    private async Task<int> Steps(Guid who, Guid question)
    {
        await using var db = PlanningDatabase.KnowledgeContext(database.Source!);
        db.UserScope = who;
        return await db.QuestionVersions.CountAsync(row => row.QuestionId == question);
    }

    private async Task<int> Stored(Guid operation)
    {
        await using var db = PlanningDatabase.KnowledgeContext(database.Source!);
        return await db.QuestionVersions.IgnoreQueryFilters().CountAsync(row => row.OperationId == operation);
    }

    // A step written directly, so that its age, owner and operation are the ones the test needs.
    private async Task Step(Guid who, Guid operation, DateTimeOffset created)
    {
        await using var db = PlanningDatabase.KnowledgeContext(database.Source!);
        db.UserScope = who;
        db.QuestionVersions.Add(
            new QuestionVersionEntry
            {
                Id = Guid.NewGuid(),
                UserId = who,
                QuestionId = Guid.NewGuid(),
                RecordVersion = 1,
                Operation = "update",
                OperationId = operation,
                Source = "web",
                BeforeJson = "{}",
                AfterJson = "{}",
                CreatedUtc = created,
            }
        );
        await db.SaveChangesAsync();
    }

    [PlanningFact]
    public async Task AMembersOldHistoryIsRemovedRecentHistoryStaysAndTheQuestionNeverGoes()
    {
        var member = Guid.NewGuid();
        var old = await Create(member, "Written long ago");
        Assert.Equal(1, await Steps(member, old));

        clock.Advance(QuestionHistoryRetention.Window + TimeSpan.FromDays(1));
        var recent = await Create(member, "Written today");

        Assert.Equal(0, await Steps(member, old));
        Assert.Equal(1, await Steps(member, recent));
        // The question itself, its text and its revision are never touched, only its history.
        var kept = await As(member, p => p.GetRequiredService<IQuestionService>().Get(old, default));
        Assert.Equal("An answer.", kept.Answer);
        Assert.Equal(1, kept.Version);
    }

    [PlanningFact]
    public async Task HistoryInsideTheWindowIsKept()
    {
        var member = Guid.NewGuid();
        var id = await Create(member, "Kept");
        clock.Advance(QuestionHistoryRetention.Window - TimeSpan.FromDays(1));
        await Create(member, "Another");
        Assert.Equal(1, await Steps(member, id));
    }

    [PlanningFact]
    public async Task TheOwnersHistoryIsNeverTrimmed()
    {
        var id = await Create(OwnerUser.OwnerId, "The owner's own knowledge");
        var member = Guid.NewGuid();
        var theirs = await Create(member, "A member's");

        clock.Advance(QuestionHistoryRetention.Window + TimeSpan.FromDays(400));
        // Both a member's save and the owner's own save sweep. Neither touches the owner's history.
        await Create(member, "Triggers a sweep");
        clock.Advance(QuestionHistoryRetention.Interval + TimeSpan.FromMinutes(1));
        await Create(OwnerUser.OwnerId, "Triggers the next sweep");

        Assert.Equal(1, await Steps(OwnerUser.OwnerId, id));
        Assert.Equal(0, await Steps(member, theirs));
    }

    [PlanningFact]
    public async Task AnOperationIsKeptWhileAnyOfItsStepsIsInsideTheWindowAndAnotherMembersSaveSweepsIt()
    {
        var quiet = Guid.NewGuid();
        var busy = Guid.NewGuid();
        await Create(busy, "First write starts the clock");
        var batch = Guid.NewGuid();
        var expired = Guid.NewGuid();
        var now = clock.Now;
        // A batch wrote one step on each side of the cutoff, and a second operation is entirely older.
        await Step(quiet, batch, now - QuestionHistoryRetention.Window - TimeSpan.FromHours(1));
        await Step(quiet, batch, now - QuestionHistoryRetention.Window + TimeSpan.FromHours(3));
        await Step(quiet, expired, now - QuestionHistoryRetention.Window - TimeSpan.FromDays(40));
        await Step(quiet, expired, now - QuestionHistoryRetention.Window - TimeSpan.FromDays(39));

        // A different member's save runs the sweep, and it sees the quiet member's rows all the same.
        clock.Advance(QuestionHistoryRetention.Interval + TimeSpan.FromMinutes(1));
        await Create(busy, "Triggers a sweep");

        Assert.Equal(2, await Stored(batch));
        Assert.Equal(0, await Stored(expired));
    }

    [PlanningFact]
    public async Task ASweepRunsAtMostOnceAnInterval()
    {
        var member = Guid.NewGuid();
        await Create(member, "First write sweeps");
        var operation = Guid.NewGuid();
        await Step(member, operation, clock.Now - QuestionHistoryRetention.Window - TimeSpan.FromDays(2));

        clock.Advance(QuestionHistoryRetention.Interval - TimeSpan.FromMinutes(1));
        await Create(member, "Inside the interval");
        Assert.Equal(1, await Stored(operation));

        clock.Advance(TimeSpan.FromMinutes(2));
        await Create(member, "After the interval");
        Assert.Equal(0, await Stored(operation));
    }

    [PlanningFact]
    public async Task AnUndoInsideTheWindowStillWorksAfterASweep()
    {
        var member = Guid.NewGuid();
        var id = await Create(member, "Draft");
        var original = await As(member, p => p.GetRequiredService<IQuestionService>().Get(id, default));
        clock.Advance(QuestionHistoryRetention.Window - TimeSpan.FromDays(2));
        await As(member, async p =>
            await p.GetRequiredService<IQuestionService>()
                .Update(id, new(original.Question, "Final answer", [], original.Version), "web", default)
        );
        clock.Advance(TimeSpan.FromDays(1));
        await Create(member, "Sweeps with the first step still inside the window");

        Assert.Equal(2, await Steps(member, id));
        var undone = await As(member, p =>
            p.GetRequiredService<IQuestionHistoryService>().Undo(id, null, default)
        );
        Assert.Equal([id], undone.Restored);
        var restored = await As(member, p => p.GetRequiredService<IQuestionService>().Get(id, default));
        Assert.Equal("An answer.", restored.Answer);
    }

    // Fails the sweep's delete with a message that quotes a question, to check what is logged and that a save lives.
    private sealed class FailingDelete : DbCommandInterceptor
    {
        public bool Fail { get; set; } = true;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) =>
            Fail && command.CommandText.StartsWith("DELETE FROM knowledge.question_versions")
                ? throw new InvalidOperationException("The question was: where is the secret key?")
                : ValueTask.FromResult(result);
    }

    private sealed class Capture : ILogger<QuestionHistoryRetention>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Lines.Add(formatter(state, exception) + (exception == null ? "" : " " + exception));
    }

    [PlanningFact]
    public async Task AFailedSweepIsLoggedWithoutQuestionTextNeverFailsTheSaveAndIsTriedAgain()
    {
        var member = Guid.NewGuid();
        var log = new Capture();
        var retention = new QuestionHistoryRetention(clock, log, OwnerUser.OwnerId);
        var failing = new FailingDelete();
        var options = new DbContextOptionsBuilder<KnowledgeDbContext>()
            .UseNpgsql(database.Source!, KnowledgeDbContext.ConfigurePostgres)
            .AddInterceptors(retention, failing)
            .Options;
        var operation = Guid.NewGuid();
        await Step(member, operation, clock.Now - QuestionHistoryRetention.Window - TimeSpan.FromDays(3));

        async Task Save()
        {
            await using var db = new KnowledgeDbContext(options) { UserScope = member };
            db.Questions.Add(
                new QuestionEntry
                {
                    Id = Guid.NewGuid(),
                    UserId = member,
                    Question = "Where is the secret key? " + Guid.NewGuid().ToString("N"),
                    Version = 1,
                    UpdatedUtc = clock.Now,
                    Source = "web",
                }
            );
            await db.SaveChangesAsync();
        }

        await Save();
        Assert.Equal(1, await Stored(operation));
        var line = Assert.Single(log.Lines);
        Assert.Contains("InvalidOperationException", line);
        Assert.DoesNotContain("secret", line);

        // The interval was given back, so the next save sweeps again and now succeeds.
        failing.Fail = false;
        await Save();
        Assert.Equal(0, await Stored(operation));
        Assert.Single(log.Lines);
    }
}
