using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

// A restore saves a safety copy first. A user who is at the archive limit gives up their oldest other archive to make
// room, so a restore always works. Every other user's folder is left alone.
public sealed class BackupRotationTests
{
    private readonly MemoryObjectStore store = new();
    private readonly TestClock clock = new(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
    private readonly Dictionary<string, Guid> users = [];

    private static BackupSnapshot Empty() => Backups.Empty(DateTimeOffset.UnixEpoch);

    // One synthetic user for each name, so two names never share archives.
    private BackupFiles Files(string name, int stored = BackupFiles.MaxStored)
    {
        if (!users.TryGetValue(name, out var user))
        {
            users[name] = user = Guid.NewGuid();
        }
        return new BackupFiles(store, TestKeys.Files, user, clock, stored);
    }

    // Saves archives one minute apart, oldest first, and returns their IDs in that order.
    private async Task<Guid[]> Fill(BackupFiles files, int count)
    {
        var ids = new List<Guid>();
        for (var index = 0; index < count; index++)
        {
            clock.Advance(TimeSpan.FromMinutes(1));
            var snapshot = Empty();
            ids.Add(await files.Save(snapshot, BackupArchive.Encode(snapshot), "manual", default));
        }
        return [.. ids];
    }

    private static async Task<Guid[]> Listed(BackupFiles files) =>
        [.. (await files.List(0, 100)).Items.Select(row => row.Id)];

    // Saves the safety copy as a restore does, and says which archive the user gave up for it.
    private static async Task<(Guid Id, Guid? Deleted)> Safety(
        BackupFiles files,
        Guid restoring,
        CancellationToken ct = default
    )
    {
        var before = await Listed(files);
        var snapshot = Empty();
        var id = await files.Save(snapshot, BackupArchive.Encode(snapshot), "safety", ct, archives =>
            RestoreRules.Oldest(archives, restoring)
        );
        var gone = before.Except(await Listed(files)).ToArray();
        return (id, gone.Length == 0 ? null : Assert.Single(gone));
    }

    [Fact]
    public async Task AUserAtTheLimitLosesTheOldestArchiveAndTheRestoreGoesAhead()
    {
        var files = Files("ana", 10);
        var ids = await Fill(files, 10);
        // The ordinary save is still refused at the limit.
        var full = await Assert.ThrowsAsync<ApiErrorException>(() =>
            files.Save(Empty(), BackupArchive.Encode(Empty()), "manual", default)
        );
        Assert.Equal(("backup_limit", 409), (full.Message, full.Status));

        clock.Advance(TimeSpan.FromMinutes(1));
        var (safety, deleted) = await Safety(files, ids[5]);

        Assert.Equal(ids[0], deleted);
        var after = await Listed(files);
        Assert.Equal(10, after.Length);
        Assert.DoesNotContain(ids[0], after);
        Assert.Contains(safety, after);
        Assert.Contains(ids[5], after);
        // The deleted archive leaves nothing behind in the store.
        Assert.Empty(await store.List(BackupKeys.Folder(users["ana"], ids[0]), default));
    }

    [Fact]
    public async Task TheArchiveBeingRestoredIsNeverTheOneThatIsDeleted()
    {
        var files = Files("ana", 3);
        var ids = await Fill(files, 3);
        clock.Advance(TimeSpan.FromMinutes(1));

        // The oldest is the one the user is restoring, so the next oldest goes instead.
        var (_, deleted) = await Safety(files, ids[0]);
        Assert.Equal(ids[1], deleted);
        Assert.Contains(ids[0], await Listed(files));
    }

    [Fact]
    public async Task AUserBelowTheLimitLosesNothing()
    {
        var files = Files("ana", 10);
        var ids = await Fill(files, 9);
        clock.Advance(TimeSpan.FromMinutes(1));

        var (safety, deleted) = await Safety(files, ids[0]);
        Assert.Null(deleted);
        Assert.Equal(10, (await Listed(files)).Length);
        Assert.Contains(safety, await Listed(files));
    }

    [Fact]
    public async Task ARestoreIsRefusedWhenTheOnlyArchiveIsTheOneBeingRestored()
    {
        var files = Files("ana", 1);
        var ids = await Fill(files, 1);
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => Safety(files, ids[0]));
        Assert.Equal(("backup_limit", 409), (refused.Message, refused.Status));
        Assert.Equal(ids, await Listed(files));
    }

    [Fact]
    public async Task AnotherUsersArchivesAreNeverTouched()
    {
        var ana = Files("ana", 2);
        var ben = Files("ben", 2);
        // The other user's archive is the oldest of all.
        var theirs = await Fill(ben, 2);
        var mine = await Fill(ana, 2);
        clock.Advance(TimeSpan.FromMinutes(1));

        var (_, deleted) = await Safety(ana, mine[1]);
        Assert.Equal(mine[0], deleted);
        Assert.Equal(theirs.Order(), (await Listed(ben)).Order());
    }

    [Fact]
    public async Task AFailedSafetyCopyKeepsTheOldestArchive()
    {
        var files = Files("ana", 3);
        var ids = await Fill(files, 3);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Safety(files, ids[2], cancelled.Token));
        // The copy was never saved, so nothing was given up, and the archive reads and verifies as before.
        Assert.Equal(ids.Order(), (await Listed(files)).Order());
        Assert.Equal(DateTimeOffset.UnixEpoch, (await files.Load(ids[0], default)).CreatedUtc);
    }

    [Fact]
    public async Task ThePageSaysTheLimit()
    {
        Assert.Equal(10, (await Files("ana", 10).List(0, 20)).Limit);
        Assert.Equal(100, (await Files("ben").List(0, 20)).Limit);
    }
}
