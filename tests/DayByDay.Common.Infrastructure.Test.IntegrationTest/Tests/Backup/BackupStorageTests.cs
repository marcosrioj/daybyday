using System.Security.Claims;
using DayByDay.Api.Host.Middleware;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Memory;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Operations.Business.Backup.Settings;
using DayByDay.Security.Business.Session.Users;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

public sealed class BackupStorageTests
{
    private static readonly Guid User = Guid.NewGuid();

    private static BackupSnapshot Empty() => Backups.Empty(DateTimeOffset.UnixEpoch);

    private static BackupFiles Files(
        MemoryObjectStore store,
        Guid? user = null,
        int stored = BackupFiles.MaxStored
    ) => new(store, user ?? User, TimeProvider.System, stored);

    [Fact]
    public async Task OnlyCompletedArchivesAreAvailable()
    {
        var store = new MemoryObjectStore();
        var files = Files(store);
        var snapshot = Empty();
        var bytes = BackupArchive.Encode(snapshot);
        var id = await files.Save(snapshot, bytes, "manual", default);
        var saved = Assert.Single((await files.List(0, 20, default)).Items);
        Assert.Equal(id, saved.Id);
        var first = await files.List(0, 20, default);
        Assert.Equal(1, first.Total);
        Assert.False(first.HasMore);
        // An offset past the end keeps the real total so a client can step back.
        var beyond = await files.List(5, 20, default);
        Assert.Empty(beyond.Items);
        Assert.Equal(1, beyond.Total);
        Assert.False(beyond.HasMore);
        var data = BackupKeys.Folder(User, id) + BackupFiles.DataName;

        // A save that is cancelled leaves nothing behind, not even a partial archive.
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            files.Save(snapshot, bytes, "safety", cancelled.Token)
        );
        Assert.Equal(2, (await store.List(BackupKeys.Root, default)).Length);
        Assert.Single((await files.List(0, 20, default)).Items);
        Assert.Equal(
            404,
            (
                await Assert.ThrowsAsync<ApiErrorException>(() => files.Download(Guid.NewGuid(), default))
            ).Status
        );

        // Data without its index is a partial write. It is never listed, and the storage check finds it.
        var partial = Guid.NewGuid();
        await store.Put(BackupKeys.Folder(User, partial) + BackupFiles.DataName, bytes, null, default);
        Assert.Single((await files.List(0, 20, default)).Items);
        var area = new BackupArea(store);
        Assert.Equal(1, (await area.Report(default)).Unreferenced);
        Assert.Equal(1, await area.Sweep(default));
        Assert.Equal(0, (await area.Report(default)).Unreferenced);

        // A changed byte is refused as a damaged archive, and a missing file as unavailable storage.
        var damaged = bytes.ToArray();
        damaged[^2] ^= 1;
        await store.Put(data, damaged, null, default);
        Assert.Equal(
            422,
            (await Assert.ThrowsAsync<ApiErrorException>(() => files.Load(id, default))).Status
        );
        await store.Delete(data, default);
        Assert.Equal(
            503,
            (await Assert.ThrowsAsync<ApiErrorException>(() => files.Download(id, default))).Status
        );
    }

    [Fact]
    public async Task AnArchiveIsListedOnlyOnceItsIndexIsStored()
    {
        var store = new MemoryObjectStore();
        var files = Files(store);
        var snapshot = Empty();
        var id = await files.Save(snapshot, BackupArchive.Encode(snapshot), "manual", default);
        var index = BackupKeys.Folder(User, id) + BackupFiles.IndexName;
        var kept = await store.Get(index, default);
        await store.Delete(index, default);
        Assert.Empty((await files.List(0, 20, default)).Items);
        await store.Put(index, kept!, null, default);
        Assert.Single((await files.List(0, 20, default)).Items);

        // The provider going down is reported as unavailable storage, never as an empty list.
        store.Down = true;
        Assert.Equal(
            503,
            (await Assert.ThrowsAsync<ApiErrorException>(() => files.List(0, 20, default))).Status
        );
    }

    [Fact]
    public async Task AUserStopsAtTheirArchiveLimitAndRemovingOneFreesAPlace()
    {
        var files = Files(new MemoryObjectStore(), Guid.NewGuid(), stored: 2);
        var snapshot = Empty();
        var bytes = BackupArchive.Encode(snapshot);
        await files.Save(snapshot, bytes, "manual", default);
        await files.Save(snapshot, bytes, "manual", default);
        var full = await Assert.ThrowsAsync<ApiErrorException>(() =>
            files.Save(snapshot, bytes, "manual", default)
        );
        Assert.Equal(("backup_limit", 409), (full.Message, full.Status));
        // The page size is not the limit: a user may still list with the usual page sizes.
        Assert.Equal(2, (await files.List(0, 100, default)).Total);
    }

    [Fact]
    public async Task EachUserKeepsTheirOwnArchivesApart()
    {
        var store = new MemoryObjectStore();
        var user = Guid.NewGuid();
        var snapshot = Empty();
        var bytes = BackupArchive.Encode(snapshot);
        var mine = Files(store, user);
        var theirs = Files(store, Guid.NewGuid());

        // A new user has an empty list, not an error.
        Assert.Empty((await mine.List(0, 20, default)).Items);
        var id = await mine.Save(snapshot, bytes, "manual", default);
        Assert.Equal(id, Assert.Single((await mine.List(0, 20, default)).Items).Id);
        Assert.Empty((await theirs.List(0, 20, default)).Items);

        // Another user cannot download or load an archive by its ID.
        Assert.Equal(
            404,
            (await Assert.ThrowsAsync<ApiErrorException>(() => theirs.Download(id, default))).Status
        );
        Assert.Equal(
            404,
            (await Assert.ThrowsAsync<ApiErrorException>(() => theirs.Load(id, default))).Status
        );
        await theirs.Save(snapshot, bytes, "manual", default);

        // Removing a user removes their archives only.
        await new BackupEraser(store).Erase(user, default);
        Assert.Empty(await store.List(BackupKeys.Prefix(user), default));
        Assert.Single((await theirs.List(0, 20, default)).Items);
    }

    [Fact]
    public async Task UploadRejectsAnOversizeHeaderBeforeReadingOrTruncatedContent()
    {
        await using var stream = new MemoryStream([1, 2, 3]);
        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            BackupUpload.Read(stream, BackupArchive.MaxBytes + 1, default)
        );
        Assert.Equal(413, error.Status);
        Assert.Equal(0, stream.Position);
        error = await Assert.ThrowsAsync<ApiErrorException>(() => BackupUpload.Read(stream, 4, default));
        Assert.Equal(422, error.Status);
    }

    private static DefaultHttpContext Signed(string path, Guid user)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.User = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(RequestUser.Claim, user.ToString())], "test")
        );
        return context;
    }

    [Theory]
    [InlineData("/api/mcp")]
    [InlineData("/api/questions")]
    [InlineData("/api/planning/tasks")]
    public async Task RestoreAndAUsersOwnRequestsCannotOverlap(string path)
    {
        var user = Guid.NewGuid();
        var gate = new BackupGate(TimeSpan.FromMilliseconds(200));
        var context = Signed(path, user);
        var middleware = new DatabaseAccessMiddleware(_ =>
        {
            // A request in flight keeps a restore of its own user out.
            var busy = Assert.Throws<ApiErrorException>(() =>
                gate.BeginRestore(user, default).GetAwaiter().GetResult()
            );
            Assert.Equal(409, busy.Status);
            return Task.CompletedTask;
        });
        await middleware.InvokeAsync(context, gate);
        using (await gate.BeginRestore(user, default))
        {
            var busy = await Assert.ThrowsAsync<ApiErrorException>(() =>
                middleware.InvokeAsync(context, gate)
            );
            Assert.Equal(503, busy.Status);
            Assert.Equal("backup_busy", busy.Message);
            Assert.Throws<ApiErrorException>(() => gate.BeginBackup(user));
        }
        await middleware.InvokeAsync(context, gate);
        using var upload = gate.BeginBackup(user);
        await Assert.ThrowsAsync<ApiErrorException>(() => gate.BeginRestore(user, default));
    }

    [Fact]
    public async Task ARestoreOfOneUserNeverHoldsBackAnotherUsersRequestsBackupsOrRestore()
    {
        var restored = Guid.NewGuid();
        var other = Guid.NewGuid();
        var gate = new BackupGate(TimeSpan.FromMilliseconds(200));
        var served = new List<string>();
        var middleware = new DatabaseAccessMiddleware(context =>
        {
            served.Add(context.Request.Path);
            return Task.CompletedTask;
        });
        using (await gate.BeginRestore(restored, default))
        {
            await middleware.InvokeAsync(Signed("/api/questions", other), gate);
            await middleware.InvokeAsync(Signed("/api/mcp", Guid.NewGuid()), gate);
            using (gate.BeginBackup(other))
            {
                // A third user is restored at the same time, and neither restore waits for the other.
                (await gate.BeginRestore(Guid.NewGuid(), default)).Dispose();
            }
            using var second = await gate.BeginRestore(other, default);
            var busy = await Assert.ThrowsAsync<ApiErrorException>(() =>
                middleware.InvokeAsync(Signed("/api/questions", restored), gate)
            );
            Assert.Equal(503, busy.Status);
        }
        Assert.Equal(["/api/questions", "/api/mcp"], served);
    }

    [Fact]
    public async Task ARestoreWaitsForTheRequestsOfItsUserAndThenBlocksNewOnes()
    {
        var user = Guid.NewGuid();
        var gate = new BackupGate(TimeSpan.FromSeconds(10));
        var request = gate.Enter(user);
        var restore = gate.BeginRestore(user, default);
        // The restore has started: the open request is told to stop, the restore waits and a new request is refused.
        Assert.True(request.Paused.IsCancellationRequested);
        Assert.False(restore.IsCompleted);
        var busy = Assert.Throws<ApiErrorException>(() => gate.Enter(user));
        Assert.Equal(503, busy.Status);
        // Another user is not held back.
        gate.Enter(Guid.NewGuid()).Dispose();

        request.Dispose();
        using var held = await restore.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Throws<ApiErrorException>(() => gate.Enter(user));
        held.Dispose();

        // After the restore the user works again, with a token that is no longer cancelled.
        using var again = gate.Enter(user);
        Assert.False(again.Paused.IsCancellationRequested);
    }

    [Fact]
    public async Task ARestoreThatCannotWaitAnyLongerGivesBackTheUserAndKeepsTheOpenRequest()
    {
        var user = Guid.NewGuid();
        var gate = new BackupGate(TimeSpan.FromMilliseconds(100));
        using var request = gate.Enter(user);
        var busy = await Assert.ThrowsAsync<ApiErrorException>(() => gate.BeginRestore(user, default));
        Assert.Equal(409, busy.Status);
        Assert.Equal("backup_busy", busy.Message);
        // The user is not left blocked, and the request that did not end still counts.
        gate.Enter(user).Dispose();
        request.Dispose();
        (await gate.BeginRestore(user, default)).Dispose();
    }

    [Fact]
    public async Task ARestoreThatTheCallerCancelsLeavesTheUserWorking()
    {
        var user = Guid.NewGuid();
        var gate = new BackupGate(TimeSpan.FromSeconds(30));
        using var request = gate.Enter(user);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gate.BeginRestore(user, cancel.Token));
        gate.Enter(user).Dispose();
    }

    [Fact]
    public async Task RequestsWithoutASessionAndMailNoticesAreNeverHeldByTheGate()
    {
        var gate = new BackupGate(TimeSpan.FromMilliseconds(100));
        var served = 0;
        var middleware = new DatabaseAccessMiddleware(_ =>
        {
            served++;
            return Task.CompletedTask;
        });
        using (await gate.BeginRestore(User, default))
        {
            var anonymous = new DefaultHttpContext();
            anonymous.Request.Path = "/api/session";
            await middleware.InvokeAsync(anonymous, gate);
            await middleware.InvokeAsync(Signed("/api/mail/push", User), gate);
            await middleware.InvokeAsync(Signed("/index.html", User), gate);
        }
        Assert.Equal(3, served);
    }

    [Fact]
    public async Task TheListSaysWhetherAnArchiveCarriesSettings()
    {
        var files = Files(new MemoryObjectStore());
        var snapshot = Empty();
        await files.Save(snapshot, BackupArchive.Encode(snapshot), "manual", default);
        Assert.False(Assert.Single((await files.List(0, 20, default)).Items).HasSettings);

        var settings = new BackupSettings(new BackupMailSettings(false, null, "UTC"));
        var withSettings = snapshot with { Settings = settings };
        var id = await files.Save(withSettings, BackupArchive.Encode(withSettings), "manual", default);
        Assert.True((await files.List(0, 20, default)).Items.Single(item => item.Id == id).HasSettings);
    }
}
