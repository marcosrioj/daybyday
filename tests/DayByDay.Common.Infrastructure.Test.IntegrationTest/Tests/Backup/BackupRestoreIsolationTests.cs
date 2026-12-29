using System.Reflection;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Commands.CreateBackup;
using DayByDay.Operations.Business.Backup.Commands.RestoreBackup;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Operations.Business.Backup.Service;
using DayByDay.Operations.Business.Backup.Settings;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Storage;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

// Answers every call of an interface with a fixed value, so a restore runs without a mailbox or a provider.
public class FixedAnswers<T> : DispatchProxy
    where T : class
{
    private Func<string, object?> answer = _ => null;

    public static T Create(Func<string, object?> answer)
    {
        var proxy = Create<T, FixedAnswers<T>>();
        ((FixedAnswers<T>)(object)proxy).answer = answer;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        var value = answer(method!.Name);
        var type = method.ReturnType;
        return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>)
            ? typeof(Task)
                .GetMethod(nameof(Task.FromResult))!
                .MakeGenericMethod(type.GenericTypeArguments[0])
                .Invoke(null, [value])
            : value;
    }
}

// A backup and a restore act for one user. Over a real database that holds two users' rows, a restore of either one
// must leave the other's questions, tags, task lists, tasks and events exactly as they were.
[Collection("planning")]
public sealed class BackupRestoreIsolationTests(PlanningDatabase database) : IDisposable
{
    private static readonly DateOnly Day = new(2026, 12, 21);
    private readonly MemoryObjectStore store = new();
    private readonly TestUser current = new(Guid.NewGuid());
    private ServiceProvider? services;

    public void Dispose()
    {
        services?.Dispose();
    }

    private ServiceProvider Services() =>
        services ??= new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton<TimeProvider>(TimeProvider.System)
            .AddSingleton<ICurrentUser>(current)
            .AddSingleton<IUserKeys>(TestKeys.Encrypted)
            .AddSingleton<IChangeLog, Log>()
            .AddQuestionBusiness()
            .BuildServiceProvider();

    private sealed class Log : IChangeLog
    {
        public Task Record(string action, string target, params FieldChange[] changes) => Task.CompletedTask;
    }

    private static readonly BackupConfiguration Configuration = new(
        FixedAnswers<IMailService>.Create(_ => new MailStatusDto(
            Connected: false,
            Provider: null,
            Email: null,
            PushConfigured: false,
            Watching: false,
            WatchExpiresUtc: null,
            TriageEnabled: false,
            TaskListId: null,
            Zone: "UTC",
            LastSyncUtc: null,
            LastChecked: 0,
            LastSkipped: 0,
            LastIgnored: 0,
            LastCreated: 0,
            LastFailed: 0,
            LastError: null,
            Failures: []
        )),
        FixedAnswers<IMcpAccessService>.Create(_ => new McpSettingsDto("", 30))
    );

    // The backup handlers of one user, as one request uses them.
    private sealed class Requests(
        KnowledgeDbContext knowledge,
        BackupFiles files,
        MemoryObjectStore store,
        TimeProvider clock,
        UserLimits? limits = null
    )
    {
        private readonly BackupGate gate = new(TimeSpan.FromSeconds(5));
        private readonly BackupCapture capture = new(knowledge, store, clock);
        private readonly TestUser user = new(knowledge.UserScope);

        public Task<Guid> Create() =>
            new CreateBackupCommandHandler(
                gate,
                files,
                capture,
                Configuration,
                knowledge,
                TestKeys.Encrypted,
                user
            ).Handle(new(), default);

        public Task<Guid> Restore(Guid id) => Restoring.Handle(new(id, "RESTORE"), default);

        // An archive that came from elsewhere is uploaded first.
        public async Task<Guid> Restore(BackupSnapshot snapshot) =>
            await Restore(await files.Save(snapshot, BackupArchive.Encode(snapshot), "upload", default));

        public RestoreBackupCommandHandler Restoring =>
            new(
                gate,
                files,
                capture,
                Configuration,
                knowledge,
                TestKeys.Encrypted,
                store,
                limits ?? new UserLimits(),
                user,
                [],
                clock
            );
    }

    private async Task<T> Backup<T>(
        Guid who,
        Func<Requests, BackupFiles, Task<T>> action,
        UserLimits? limits = null
    )
    {
        await using var knowledge = PlanningDatabase.KnowledgeContext(database.Source!);
        knowledge.UserScope = who;
        var files = new BackupFiles(store, TestKeys.Files, who, TimeProvider.System);
        return await action(new Requests(knowledge, files, store, TimeProvider.System, limits), files);
    }

    private async Task Question(Guid who, string title)
    {
        current.UserId = who;
        using var scope = Services().CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<IQuestionService>()
            .Create(
                new(title + " " + Guid.NewGuid().ToString("N"), "An answer.", ["Tag " + title]),
                "web",
                default
            );
    }

    private async Task Plan(Guid who, string title)
    {
        using var h = new PlanningHarness(database.Source!, who);
        await h.Tasks.Create(new("@default", title, "", Day, false), CancellationToken.None);
        await h.Calendar.Create(
            new(
                Guid.NewGuid().ToString("N"),
                title,
                "",
                "UTC",
                StartUtc: new DateTimeOffset(2026, 12, 22, 14, 0, 0, TimeSpan.Zero),
                EndUtc: new DateTimeOffset(2026, 12, 22, 15, 0, 0, TimeSpan.Zero)
            ),
            CancellationToken.None
        );
    }

    private async Task Seed(Guid who, string name, int count)
    {
        for (var index = 0; index < count; index++)
        {
            await Question(who, $"{name} question {index}");
            await Plan(who, $"{name} plan {index}");
        }
    }

    // Everything a user owns that a backup covers, in a form that two reads can be compared. The text of a question is
    // opened, because a restore encrypts it again.
    private async Task<string> Fingerprint(Guid who)
    {
        UserKey? key = TestKeys.Of(who);
        await using var knowledge = PlanningDatabase.KnowledgeContext(database.Source!);
        knowledge.UserScope = who;
        await using var planning = PlanningDatabase.Context(database.Source!);
        var parts = new List<string>
        {
            string.Join(
                ",",
                (await knowledge.Questions.AsNoTracking().OrderBy(row => row.Id).ToListAsync()).Select(row =>
                    row.Id + key.OpenQuestion(row.Id, row.Question) + key.OpenAnswer(row.Id, row.Answer)
                )
            ),
            string.Join(
                ",",
                await knowledge.Tags.OrderBy(row => row.Id).Select(row => row.Id + row.Name).ToListAsync()
            ),
            string.Join(
                ",",
                await planning
                    .TaskLists.Where(row => row.UserId == who)
                    .OrderBy(row => row.Id)
                    .Select(row => row.Id + row.Title + row.SyncState)
                    .ToListAsync()
            ),
            string.Join(
                ",",
                await planning
                    .Tasks.Where(row => row.UserId == who)
                    .OrderBy(row => row.Id)
                    .Select(row => row.Id + row.Title + row.Version + row.SyncState)
                    .ToListAsync()
            ),
            string.Join(
                ",",
                await planning
                    .Events.Where(row => row.UserId == who)
                    .OrderBy(row => row.Id)
                    .Select(row => row.Id + row.Title + row.SyncState)
                    .ToListAsync()
            ),
        };
        return string.Join("\n", parts);
    }

    private async Task RestoreLeavesTheOtherUserAlone(Guid restored, Guid kept)
    {
        var restoredName = "R" + Guid.NewGuid().ToString("N")[..6];
        await Seed(restored, restoredName, 2);
        await Seed(kept, "K" + Guid.NewGuid().ToString("N")[..6], 3);

        var id = await Backup(restored, (db, _) => db.Create());
        var snapshot = await Backup(restored, (_, files) => files.Load(id, default));
        // An archive carries no user ID, so the rows that it holds are checked by identity.
        await using (var planning = PlanningDatabase.Context(database.Source!))
        {
            var own = await planning
                .Tasks.Where(row => row.UserId == restored)
                .Select(row => row.Id)
                .ToListAsync();
            Assert.NotEmpty(own);
            Assert.Equal(own.Order(), snapshot.Planning.Tasks.Select(row => row.Id).Order());
        }
        await using (var reader = PlanningDatabase.KnowledgeContext(database.Source!))
        {
            reader.UserScope = kept;
            var keptQuestions = await reader.Questions.Select(row => row.Id).ToListAsync();
            Assert.NotEmpty(keptQuestions);
            reader.UserScope = restored;
            var ownQuestions = await reader.Questions.Select(row => row.Id).ToListAsync();
            Assert.Equal(ownQuestions.Order(), snapshot.Questions.Select(row => row.Id).Order());
            Assert.Empty(snapshot.Questions.Select(row => row.Id).Intersect(keptQuestions));
        }

        var atBackup = await Fingerprint(restored);
        var keptBefore = await Fingerprint(kept);

        // The restored user changes after the backup.
        await Question(restored, restoredName + " later");
        await Plan(restored, restoredName + " later");
        Assert.NotEqual(atBackup, await Fingerprint(restored));
        Assert.Equal(keptBefore, await Fingerprint(kept));

        await Backup(restored, (db, _) => db.Restore(id));

        Assert.Equal(atBackup, await Fingerprint(restored));
        Assert.Equal(keptBefore, await Fingerprint(kept));
    }

    // A file's bytes live in the object store, but an archive must still carry them, so that a backup can move to another
    // installation. Capturing reads each file back, and restoring writes it into the store again.
    [PlanningFact]
    public async Task AttachmentsTravelThroughAnArchiveAndComeBackIntoTheStore()
    {
        var user = Guid.NewGuid();
        var other = Guid.NewGuid();
        await Plan(user, "with a file");
        var content = "Receipt for the archive"u8.ToArray();
        Guid owner;
        await using (var planning = PlanningDatabase.Context(database.Source!))
        {
            owner = await planning.Tasks.Where(row => row.UserId == user).Select(row => row.Id).FirstAsync();
        }
        var attachment = Guid.NewGuid();
        var key = AttachmentKeys.For(user, attachment);
        await using (var planning = PlanningDatabase.Context(database.Source!))
        {
            planning.Attachments.Add(
                new AttachmentEntry
                {
                    Id = attachment,
                    UserId = user,
                    OwnerKind = "task",
                    OwnerId = owner,
                    FileName = "receipt.txt",
                    ContentType = "text/plain",
                    SizeBytes = content.Length,
                    Sha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content)),
                    StorageKey = key,
                    CreatedUtc = DateTimeOffset.UnixEpoch,
                }
            );
            await planning.SaveChangesAsync();
        }
        await store.Put(key, content, null, default);
        var neighbour = AttachmentKeys.For(other, Guid.NewGuid());
        await store.Put(neighbour, new byte[] { 7 }, null, default);

        var id = await Backup(user, (db, _) => db.Create());
        var snapshot = await Backup(user, (_, files) => files.Load(id, default));
        var carried = Assert.Single(snapshot.Planning.Attachments);
        Assert.Equal(content, carried.Content);

        // The file is lost from the store and an unrelated file appears under the user's prefix.
        await store.Delete(key, default);
        var stray = AttachmentKeys.For(user, Guid.NewGuid());
        await store.Put(stray, new byte[] { 1 }, null, default);
        await Backup(user, (db, _) => db.Restore(id));

        Assert.Equal(content, await store.Get(key, default));
        Assert.Null(await store.Get(stray, default));
        // Another user's files are never touched by a restore.
        Assert.Equal(new byte[] { 7 }, await store.Get(neighbour, default));
        await using (var planning = PlanningDatabase.Context(database.Source!))
        {
            var row = await planning.Attachments.AsNoTracking().SingleAsync(item => item.Id == attachment);
            Assert.Equal(key, row.StorageKey);
            Assert.Equal(content.Length, row.SizeBytes);
        }

        // A stored file that went missing stops the backup instead of producing an archive that cannot restore it.
        await store.Delete(key, default);
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() => Backup(user, (db, _) => db.Create()));
        Assert.Equal(("attachment_unavailable", 503), (missing.Message, missing.Status));
    }

    [PlanningFact]
    public async Task ARestoreOfOneUserNeverChangesAnotherUser()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await RestoreLeavesTheOtherUserAlone(first, second);
        await RestoreLeavesTheOtherUserAlone(second, first);
    }

    // Passes a command straight to its handler, as the mediator does.
    private sealed class Direct(RestoreBackupCommandHandler handler) : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken ct) =>
            request is RestoreBackupCommand command
                ? (Task<TResponse>)(object)handler.Handle(command, ct)
                : throw new NotSupportedException();

        public Task Send<TRequest>(TRequest request, CancellationToken ct)
            where TRequest : IRequest => throw new NotSupportedException();

        public Task<object?> Send(object request, CancellationToken ct) => throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
            IStreamRequest<TResponse> request,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    // Through the service, as the API calls it: a user whose folder is full restores anyway, the oldest other archive
    // goes and the other user's data and archives are untouched.
    [PlanningFact]
    public async Task ARestoreWithAFullFolderDeletesTheOldestAndSavesTheCopy()
    {
        var user = Guid.NewGuid();
        var other = Guid.NewGuid();
        await Seed(user, "M", 2);
        await Seed(other, "O", 2);
        var clock = new TestClock(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
        await using var knowledge = PlanningDatabase.KnowledgeContext(database.Source!);
        knowledge.UserScope = user;
        var files = new BackupFiles(store, TestKeys.Files, user, clock, 3);
        var db = new Requests(knowledge, files, store, clock);

        var ids = new List<Guid>();
        for (var index = 0; index < 3; index++)
        {
            clock.Advance(TimeSpan.FromMinutes(1));
            ids.Add(await db.Create());
        }
        var otherBefore = await Fingerprint(other);
        var atBackup = await Fingerprint(user);
        await Question(user, "later");
        Assert.Equal(3, (await files.List(0, 20)).Total);

        var handler = db.Restoring;
        clock.Advance(TimeSpan.FromMinutes(1));
        var safety = await new BackupService(new Direct(handler)).Restore(ids[1], "RESTORE", default);

        // The answer is the safety copy's ID alone. The deleted archive shows in the folder: the oldest other one is gone.
        var page = await files.List(0, 20);
        Assert.Equal(3, page.Total);
        Assert.Equal(3, page.Limit);
        Assert.DoesNotContain(page.Items, row => row.Id == ids[0]);
        Assert.Contains(page.Items, row => row.Id == safety && row.Source == "safety");
        Assert.Contains(page.Items, row => row.Id == ids[1]);
        Assert.Equal(atBackup, await Fingerprint(user));
        Assert.Equal(otherBefore, await Fingerprint(other));

        // A wrong confirmation changes nothing.
        var wrong = await Assert.ThrowsAsync<ApiErrorException>(() =>
            new BackupService(new Direct(handler)).Restore(ids[1], "restore", default)
        );
        Assert.Equal("restore_confirmation", wrong.Message);
        Assert.Equal(3, (await files.List(0, 20)).Total);
    }

    // A restore counts against the user's limits: what the archive holds becomes what they keep. An archive that would
    // pass one is refused before a safety copy is saved, before an old archive is deleted and before any row changes.
    [PlanningFact]
    public async Task ARestoreThatWouldPassALimitIsRefusedBeforeAnythingChanges()
    {
        var user = Guid.NewGuid();
        await Seed(user, "L", 3);
        var id = await Backup(user, (db, _) => db.Create());
        var atBackup = await Fingerprint(user);
        await Question(user, "later");
        await Plan(user, "later");
        var changed = await Fingerprint(user);

        foreach (
            var (limits, code) in new[]
            {
                (new UserLimits { Questions = 2 }, "question_limit"),
                (new UserLimits { Tasks = 2 }, "task_limit"),
                (new UserLimits { Events = 2 }, "event_limit"),
            }
        )
        {
            var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
                Backup(user, (db, _) => db.Restore(id), limits)
            );
            Assert.Equal((code, 409), (refused.Message, refused.Status));
            // Nothing was replaced and no safety copy was saved.
            Assert.Equal(changed, await Fingerprint(user));
            Assert.Equal(
                1,
                await Backup(user, (_, files) => files.List(0, 20).ContinueWith(page => page.Result.Total))
            );
        }

        // Another stored archive changes nothing: the refusal still comes before any safety copy is saved.
        await Backup(user, (db, _) => db.Create());
        var tight = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Backup(user, (db, _) => db.Restore(id), new UserLimits { Tasks = 2 })
        );
        Assert.Equal("task_limit", tight.Message);
        Assert.Equal(
            2,
            await Backup(user, (_, files) => files.List(0, 20).ContinueWith(page => page.Result.Total))
        );

        // Exactly at the limit is allowed, and so is a limit of 0.
        await Backup(
            user,
            (db, _) => db.Restore(id),
            new UserLimits
            {
                Questions = 3,
                Tasks = 3,
                Events = 3,
            }
        );
        Assert.Equal(atBackup, await Fingerprint(user));
        await Backup(
            user,
            (db, _) => db.Restore(id),
            new UserLimits
            {
                Questions = 0,
                Tasks = 0,
                Events = 0,
            }
        );
    }

    // The same person has another user ID on a fresh installation. Their archive opens there, and every row and file in it
    // becomes theirs under the new ID.
    [PlanningFact]
    public async Task AnArchiveRestoresUnderAnotherUserIdOnceItsRowsAreGone()
    {
        var before = Guid.NewGuid();
        var after = Guid.NewGuid();
        await Seed(before, "Moved", 2);
        await using (var planning = PlanningDatabase.Context(database.Source!))
        {
            planning.SyncCursors.Add(
                new SyncCursorEntry
                {
                    UserId = before,
                    Provider = "google",
                    Name = SyncCursorEntry.Account,
                    Value = "account-1",
                    UpdatedUtc = DateTimeOffset.UnixEpoch,
                }
            );
            await planning.SaveChangesAsync();
        }
        var id = await Backup(before, (db, _) => db.Create());
        var snapshot = await Backup(before, (_, files) => files.Load(id, default));
        var expected = await Fingerprint(before);
        // The other installation has none of these rows.
        await Backup(before, (db, _) => db.Restore(Backups.Empty(DateTimeOffset.UnixEpoch)));

        await Backup(after, (db, _) => db.Restore(snapshot));

        Assert.Equal(expected, await Fingerprint(after));
        await using (var planning = PlanningDatabase.Context(database.Source!))
        {
            var account = await planning.SyncCursors.SingleAsync(row => row.UserId == after);
            Assert.Equal(
                ("google", SyncCursorEntry.Account, "account-1"),
                (account.Provider, account.Name, account.Value)
            );
        }
        // The restored questions can be used like any other.
        await Question(after, "Written after the move");
    }

    // An archive made for one user holds that user's row identities. While those rows still exist, restoring it for
    // another user would collide with rows it must not replace, so it is refused as a whole and neither user loses or
    // gains anything.
    [PlanningFact]
    public async Task AnArchiveOfOneUserCannotBeRestoredForAnotherAndChangesNothing()
    {
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        await Seed(owner, "A", 1);
        await Seed(other, "B", 1);
        var id = await Backup(owner, (db, _) => db.Create());
        var snapshot = await Backup(owner, (_, files) => files.Load(id, default));
        var ownerBefore = await Fingerprint(owner);
        var otherBefore = await Fingerprint(other);

        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Backup(other, (db, _) => db.Restore(snapshot))
        );
        Assert.Equal("invalid_backup", error.Message);
        Assert.Equal(422, error.Status);
        Assert.Equal(ownerBefore, await Fingerprint(owner));
        Assert.Equal(otherBefore, await Fingerprint(other));
    }

    // A restore holds its user's question lock while it swaps the rows. Another user's question writes carry on, and
    // the same user's wait for the restore.
    [PlanningFact]
    public async Task TheQuestionLockOfARestoreHoldsBackOnlyItsOwnUser()
    {
        var restored = Guid.NewGuid();
        var other = Guid.NewGuid();
        await using var holder = PlanningDatabase.KnowledgeContext(database.Source!);
        holder.UserScope = restored;
        await using var tx = await holder.Database.BeginTransactionAsync();
        await holder.AcquireLock(7443003, holder.UserScope, default);

        await Question(other, "Not held back").WaitAsync(TimeSpan.FromSeconds(10));
        await Question(Guid.NewGuid(), "Not held back either").WaitAsync(TimeSpan.FromSeconds(10));

        var waiting = Question(restored, "Waits for the restore");
        await Task.Delay(400);
        Assert.False(waiting.IsCompleted);

        await tx.CommitAsync();
        await waiting.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
