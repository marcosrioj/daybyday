using System.Reflection;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Knowledge.Common.Persistence.DbContext;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Operations.Business.Backup.Commands.RestoreBackup;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Operations.Business.Backup.Service;
using DayByDay.Operations.Business.Backup.Settings;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Storage;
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
            .AddSingleton<IChangeLog, Log>()
            .AddQuestionBusiness()
            .BuildServiceProvider();

    private sealed class Log : IChangeLog
    {
        public Task Record(string action, string target, params FieldChange[] changes) => Task.CompletedTask;
    }

    private static readonly BackupConfiguration Configuration = new(
        FixedAnswers<IMailService>.Create(_ => new MailStatusDto(
            false,
            null,
            false,
            null,
            null,
            null,
            null,
            false,
            null,
            false,
            null,
            "UTC",
            null,
            0,
            0,
            0,
            0,
            0,
            null,
            []
        )),
        FixedAnswers<IOpenAiService>.Create(_ => new OpenAiChoiceDto("chatgpt", null, null, null, null))
    );

    private async Task<T> Backup<T>(
        Guid who,
        Func<BackupDatabase, BackupFiles, Task<T>> action,
        MemberLimits? limits = null
    )
    {
        await using var knowledge = PlanningDatabase.KnowledgeContext(database.Source!);
        knowledge.UserScope = who;
        var files = new BackupFiles(store, who, TimeProvider.System);
        return await action(
            new BackupDatabase(knowledge, files, Configuration, store, TimeProvider.System, limits),
            files
        );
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

    // Everything a user owns that a backup covers, in a form that two reads can be compared.
    private async Task<string> Fingerprint(Guid who)
    {
        await using var knowledge = PlanningDatabase.KnowledgeContext(database.Source!);
        knowledge.UserScope = who;
        await using var planning = PlanningDatabase.Context(database.Source!);
        var parts = new List<string>
        {
            string.Join(
                ",",
                await knowledge
                    .Questions.OrderBy(row => row.Id)
                    .Select(row => row.Id + row.Question)
                    .ToListAsync()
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

        var id = await Backup(restored, (db, _) => db.Create(default));
        var snapshot = await Backup(restored, (_, files) => files.Load(id, default));
        // The archive names only the user's own rows, and the other user's never entered it.
        Assert.NotNull(snapshot.Planning);
        Assert.All(snapshot.Planning!.Tasks, row => Assert.Equal(restored, row.UserId));
        Assert.All(snapshot.Planning.Events, row => Assert.Equal(restored, row.UserId));
        Assert.All(snapshot.Planning.TaskLists, row => Assert.Equal(restored, row.UserId));
        // The archive format carries no user ID for questions, so the rows that it holds are checked by identity.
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

        await Backup(restored, (db, _) => db.Restore(snapshot, id, default));

        Assert.Equal(atBackup, await Fingerprint(restored));
        Assert.Equal(keptBefore, await Fingerprint(kept));
    }

    // A file's bytes live in the object store, but an archive must still carry them, so that a backup can move to another
    // installation. Capturing reads each file back, and restoring writes it into the store again.
    [PlanningFact]
    public async Task AttachmentsTravelThroughAnArchiveAndComeBackIntoTheStore()
    {
        var member = Guid.NewGuid();
        var other = Guid.NewGuid();
        await Plan(member, "with a file");
        var content = "Receipt for the archive"u8.ToArray();
        Guid owner;
        await using (var planning = PlanningDatabase.Context(database.Source!))
        {
            owner = await planning
                .Tasks.Where(row => row.UserId == member)
                .Select(row => row.Id)
                .FirstAsync();
        }
        var attachment = Guid.NewGuid();
        var key = AttachmentKeys.For(member, attachment);
        await using (var planning = PlanningDatabase.Context(database.Source!))
        {
            planning.Attachments.Add(
                new AttachmentEntry
                {
                    Id = attachment,
                    UserId = member,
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

        var id = await Backup(member, (db, _) => db.Create(default));
        var snapshot = await Backup(member, (_, files) => files.Load(id, default));
        var carried = Assert.Single(snapshot.Planning!.Attachments);
        Assert.Equal(content, carried.Content);
        Assert.Null(carried.StorageKey);

        // The file is lost from the store and an unrelated file appears under the member's prefix.
        await store.Delete(key, default);
        var stray = AttachmentKeys.For(member, Guid.NewGuid());
        await store.Put(stray, new byte[] { 1 }, null, default);
        await Backup(member, (db, _) => db.Restore(snapshot, id, default));

        Assert.Equal(content, await store.Get(key, default));
        Assert.Null(await store.Get(stray, default));
        // Another user's files are never touched by a restore.
        Assert.Equal(new byte[] { 7 }, await store.Get(neighbour, default));
        await using (var planning = PlanningDatabase.Context(database.Source!))
        {
            var row = await planning.Attachments.AsNoTracking().SingleAsync(item => item.Id == attachment);
            Assert.Equal(key, row.StorageKey);
            Assert.Null(row.Content);
        }

        // A stored file that went missing stops the backup instead of producing an archive that cannot restore it.
        await store.Delete(key, default);
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Backup(member, (db, _) => db.Create(default))
        );
        Assert.Equal(("attachment_unavailable", 503), (missing.Message, missing.Status));
    }

    [PlanningFact]
    public async Task ARestoreOfOneMemberNeverChangesAnotherMember()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await RestoreLeavesTheOtherUserAlone(first, second);
        await RestoreLeavesTheOtherUserAlone(second, first);
    }

    [PlanningFact]
    public async Task ARestoreOfTheOwnerNeverChangesAMemberAndTheOtherWayAround()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var member = Guid.NewGuid();
        await RestoreLeavesTheOtherUserAlone(OwnerUser.OwnerId, member);
        await RestoreLeavesTheOtherUserAlone(member, OwnerUser.OwnerId);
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

    // Through the service, as the API calls it: a member whose folder is full restores anyway, the oldest other archive
    // goes, the response names it and the other user's data and archives are untouched.
    [PlanningFact]
    public async Task AMemberRestoreWithAFullFolderDeletesTheOldestSavesTheCopyAndSaysSo()
    {
        var member = Guid.NewGuid();
        var other = Guid.NewGuid();
        await Seed(member, "M", 2);
        await Seed(other, "O", 2);
        var clock = new TestClock(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
        await using var knowledge = PlanningDatabase.KnowledgeContext(database.Source!);
        knowledge.UserScope = member;
        var files = new BackupFiles(store, member, clock, 3, true);
        var db = new BackupDatabase(knowledge, files, Configuration, store, clock);

        var ids = new List<Guid>();
        for (var index = 0; index < 3; index++)
        {
            clock.Advance(TimeSpan.FromMinutes(1));
            ids.Add(await db.Create(default));
        }
        var otherBefore = await Fingerprint(other);
        var atBackup = await Fingerprint(member);
        await Question(member, "later");
        Assert.Equal(3, (await files.List(0, 20, default)).Total);

        var handler = new RestoreBackupCommandHandler(
            new BackupGate(TimeSpan.FromSeconds(5)),
            files,
            db,
            new TestUser(member)
        );
        clock.Advance(TimeSpan.FromMinutes(1));
        var safety = await new BackupService(new Direct(handler)).Restore(ids[1], "RESTORE", default);

        // The answer is the safety copy's ID alone. The deleted archive shows in the folder: the oldest other one is gone.
        var page = await files.List(0, 20, default);
        Assert.Equal(3, page.Total);
        Assert.Equal((3, true), (page.Limit, page.ReplacesOldest));
        Assert.DoesNotContain(page.Items, row => row.Id == ids[0]);
        Assert.Contains(page.Items, row => row.Id == safety && row.Source == "safety");
        Assert.Contains(page.Items, row => row.Id == ids[1]);
        Assert.Equal(atBackup, await Fingerprint(member));
        Assert.Equal(otherBefore, await Fingerprint(other));

        // A wrong confirmation changes nothing.
        var wrong = await Assert.ThrowsAsync<ApiErrorException>(() =>
            new BackupService(new Direct(handler)).Restore(ids[1], "restore", default)
        );
        Assert.Equal("restore_confirmation", wrong.Message);
        Assert.Equal(3, (await files.List(0, 20, default)).Total);
    }

    // A restore counts against a member's limits: what the archive holds becomes what they keep. An archive that would
    // pass one is refused before a safety copy is saved, before an old archive is deleted and before any row changes.
    [PlanningFact]
    public async Task ARestoreThatWouldPassAMemberLimitIsRefusedBeforeAnythingChanges()
    {
        var member = Guid.NewGuid();
        await Seed(member, "L", 3);
        var id = await Backup(member, (db, _) => db.Create(default));
        var snapshot = await Backup(member, (_, files) => files.Load(id, default));
        var atBackup = await Fingerprint(member);
        await Question(member, "later");
        await Plan(member, "later");
        var changed = await Fingerprint(member);

        foreach (
            var (limits, code) in new[]
            {
                (new MemberLimits { Questions = 2 }, "question_limit"),
                (new MemberLimits { Tasks = 2 }, "task_limit"),
                (new MemberLimits { Events = 2 }, "event_limit"),
            }
        )
        {
            var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
                Backup(member, (db, _) => db.Restore(snapshot, id, default), limits)
            );
            Assert.Equal((code, 409), (refused.Message, refused.Status));
            // Nothing was replaced and no safety copy was saved.
            Assert.Equal(changed, await Fingerprint(member));
            Assert.Equal(
                1,
                await Backup(member, (_, files) =>
                    files.List(0, 20, default).ContinueWith(page => page.Result.Total)
                )
            );
        }

        // Another stored archive changes nothing: the refusal still comes before any safety copy is saved.
        var second = await Backup(member, (db, _) => db.Create(default));
        var tight = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Backup(member, (db, _) => db.Restore(snapshot, second, default), new MemberLimits { Tasks = 2 })
        );
        Assert.Equal("task_limit", tight.Message);
        Assert.Equal(
            2,
            await Backup(member, (_, files) =>
                files.List(0, 20, default).ContinueWith(page => page.Result.Total)
            )
        );

        // Exactly at the limit is allowed, and so is a limit of 0.
        await Backup(
            member,
            (db, _) => db.Restore(snapshot, id, default),
            new MemberLimits
            {
                Questions = 3,
                Tasks = 3,
                Events = 3,
            }
        );
        Assert.Equal(atBackup, await Fingerprint(member));
        await Backup(
            member,
            (db, _) => db.Restore(snapshot, id, default),
            new MemberLimits
            {
                Questions = 0,
                Tasks = 0,
                Events = 0,
            }
        );
    }

    [PlanningFact]
    public async Task AnArchiveWithoutPlanningDataCountsOnlyQuestionsAndTheOwnerIsNeverLimited()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var member = Guid.NewGuid();
        await Seed(member, "P", 3);
        var id = await Backup(member, (db, _) => db.Create(default));
        var snapshot = await Backup(member, (_, files) => files.Load(id, default));
        // An older archive leaves tasks and events alone, so the task and event limits do not apply to it.
        var older = snapshot with { Planning = null };
        await Backup(
            member,
            (db, _) => db.Restore(older, id, default),
            new MemberLimits { Tasks = 1, Events = 1 }
        );
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Backup(member, (db, _) => db.Restore(older, id, default), new MemberLimits { Questions = 1 })
        );
        Assert.Equal("question_limit", refused.Message);

        // The owner restores whatever they hold, whatever the limits say.
        var ownerId = await Backup(OwnerUser.OwnerId, (db, _) => db.Create(default));
        var ownerSnapshot = await Backup(OwnerUser.OwnerId, (_, files) => files.Load(ownerId, default));
        await Backup(
            OwnerUser.OwnerId,
            (db, _) => db.Restore(ownerSnapshot, ownerId, default),
            new MemberLimits
            {
                Questions = 1,
                Tasks = 1,
                Events = 1,
            }
        );
    }

    // An archive made for one user holds that user's row identities. Restored for another user it would collide with
    // rows it must not replace, so it is refused as a whole and neither user loses or gains anything.
    [PlanningFact]
    public async Task AnArchiveOfOneUserCannotBeRestoredForAnotherAndChangesNothing()
    {
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        await Seed(owner, "A", 1);
        await Seed(other, "B", 1);
        var id = await Backup(owner, (db, _) => db.Create(default));
        var snapshot = await Backup(owner, (_, files) => files.Load(id, default));
        var ownerBefore = await Fingerprint(owner);
        var otherBefore = await Fingerprint(other);

        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Backup(other, (db, _) => db.Restore(snapshot, id, default))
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
