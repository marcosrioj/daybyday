using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

// A restore saves a safety copy first. A member who is at their archive limit gives up their oldest other archive to
// make room, so a restore always works. The owner's limit and every other user's folder are left alone.
public sealed class BackupRotationTests
{
    private readonly MemoryObjectStore store = new();
    private readonly TestClock clock = new(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
    private readonly Dictionary<string, Guid> users = [];

    private static BackupSnapshot Empty() => new(DateTimeOffset.UnixEpoch, [], [], [], []);

    // One synthetic user for each name, so two names never share archives.
    private BackupFiles Files(string name, int stored = BackupFiles.MaxStored, bool rotates = false)
    {
        if (!users.TryGetValue(name, out var user))
        {
            users[name] = user = Guid.NewGuid();
        }
        return new BackupFiles(store, user, clock, stored, rotates);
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
        [.. (await files.List(0, 100, default)).Items.Select(row => row.Id)];

    private static Task<(Guid Id, Guid? Deleted)> Safety(BackupFiles files, Guid restoring)
    {
        var snapshot = Empty();
        return files.SaveSafety(snapshot, BackupArchive.Encode(snapshot), restoring, default);
    }

    [Fact]
    public async Task AMemberAtTheLimitLosesTheOldestArchiveAndTheRestoreGoesAhead()
    {
        var files = Files("member", 10, true);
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
        Assert.Empty(await store.List(BackupKeys.Folder(users["member"], ids[0]), default));
    }

    [Fact]
    public async Task TheArchiveBeingRestoredIsNeverTheOneThatIsDeleted()
    {
        var files = Files("member", 3, true);
        var ids = await Fill(files, 3);
        clock.Advance(TimeSpan.FromMinutes(1));

        // The oldest is the one the member is restoring, so the next oldest goes instead.
        var (_, deleted) = await Safety(files, ids[0]);
        Assert.Equal(ids[1], deleted);
        Assert.Contains(ids[0], await Listed(files));
    }

    [Fact]
    public async Task AMemberBelowTheLimitLosesNothing()
    {
        var files = Files("member", 10, true);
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
        var files = Files("member", 1, true);
        var ids = await Fill(files, 1);
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => Safety(files, ids[0]));
        Assert.Equal(("backup_limit", 409), (refused.Message, refused.Status));
        Assert.Equal(ids, await Listed(files));
    }

    [Fact]
    public async Task TheOwnerAtTheLimitIsStillRefusedAndNothingIsDeleted()
    {
        var files = Files("owner", 3);
        var ids = await Fill(files, 3);
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => Safety(files, ids[2]));
        Assert.Equal(("backup_limit", 409), (refused.Message, refused.Status));
        Assert.Equal(ids.Order(), (await Listed(files)).Order());
    }

    [Fact]
    public async Task AnotherUsersArchivesAreNeverTouched()
    {
        var member = Files("member", 2, true);
        var other = Files("other", 2, true);
        // The other user's archive is the oldest of all.
        var theirs = await Fill(other, 2);
        var mine = await Fill(member, 2);
        clock.Advance(TimeSpan.FromMinutes(1));

        var (_, deleted) = await Safety(member, mine[1]);
        Assert.Equal(mine[0], deleted);
        Assert.Equal(theirs.Order(), (await Listed(other)).Order());
    }

    [Fact]
    public async Task AFailedSafetyCopyKeepsTheOldestArchive()
    {
        var files = Files("member", 3, true);
        var ids = await Fill(files, 3);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var snapshot = Empty();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            files.SaveSafety(snapshot, BackupArchive.Encode(snapshot), ids[2], cancelled.Token)
        );
        // The copy was never saved, so nothing was given up, and the archive reads and verifies as before.
        Assert.Equal(ids.Order(), (await Listed(files)).Order());
        Assert.Equal(DateTimeOffset.UnixEpoch, (await files.Load(ids[0], default)).CreatedUtc);
    }

    [Fact]
    public async Task ThePageSaysTheLimitAndWhetherARestoreReplacesTheOldest()
    {
        Assert.Equal((10, true), await Page(Files("member", 10, true)));
        Assert.Equal((100, false), await Page(Files("owner")));
    }

    private static async Task<(int Limit, bool ReplacesOldest)> Page(BackupFiles files)
    {
        var page = await files.List(0, 20, default);
        return (page.Limit, page.ReplacesOldest);
    }
}
