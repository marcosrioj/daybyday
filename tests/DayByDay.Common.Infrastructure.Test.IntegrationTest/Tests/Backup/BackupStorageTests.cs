using System.Security.Claims;
using DayByDay.Api.Host.Middleware;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

public sealed class BackupStorageTests
{
    private static BackupSnapshot Empty() => new(DateTimeOffset.UnixEpoch, [], [], [], []);

    [Fact]
    public async Task OnlyCompletedPrivateArchivesAreAvailable()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var files = new BackupFiles(folder.FullName, TimeProvider.System);
            var snapshot = Empty();
            var bytes = BackupArchive.Encode(snapshot);
            var id = await files.Save(snapshot, bytes, "manual", default);
            var saved = Assert.Single(files.List(0, 20).Items);
            Assert.Equal(id, saved.Id);
            var first = files.List(0, 20);
            Assert.Equal(1, first.Total);
            Assert.False(first.HasMore);
            // An offset past the end keeps the real total so a client can step back.
            var beyond = files.List(5, 20);
            Assert.Empty(beyond.Items);
            Assert.Equal(1, beyond.Total);
            Assert.False(beyond.HasMore);
            var path = Path.Combine(folder.FullName, id.ToString("N"), "backup.daybyday.json");
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));

            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                files.Save(snapshot, bytes, "safety", cancelled.Token)
            );
            Assert.Single(folder.GetDirectories());
            Assert.Single(files.List(0, 20).Items);
            Assert.Equal(
                404,
                (
                    await Assert.ThrowsAsync<ApiErrorException>(() => files.Download(Guid.NewGuid(), default))
                ).Status
            );
            bytes[^2] ^= 1;
            await File.WriteAllBytesAsync(path, bytes, default);
            Assert.Equal(
                422,
                (await Assert.ThrowsAsync<ApiErrorException>(() => files.Load(id, default))).Status
            );
            File.Move(path, path + ".hidden");
            File.CreateSymbolicLink(path, path + ".hidden");
            Assert.Equal(
                503,
                (await Assert.ThrowsAsync<ApiErrorException>(() => files.Download(id, default))).Status
            );
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task AMemberStopsAtTheirArchiveLimitAndRemovingOneFreesAPlace()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            File.SetUnixFileMode(
                folder.FullName,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            );
            var files = new BackupFiles(
                BackupFolders.For(folder.FullName, Guid.NewGuid()),
                TimeProvider.System,
                stored: 2
            );
            var snapshot = Empty();
            var bytes = BackupArchive.Encode(snapshot);
            await files.Save(snapshot, bytes, "manual", default);
            await files.Save(snapshot, bytes, "manual", default);
            var full = await Assert.ThrowsAsync<ApiErrorException>(() =>
                files.Save(snapshot, bytes, "manual", default)
            );
            Assert.Equal(("backup_limit", 409), (full.Message, full.Status));
            // The page size is not the limit: a member may still list with the usual page sizes.
            Assert.Equal(2, files.List(0, 100).Total);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task EachMemberKeepsTheirOwnArchivesApartFromTheOwnersAndEachOther()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            File.SetUnixFileMode(
                folder.FullName,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            );
            var member = Guid.NewGuid();
            var other = Guid.NewGuid();
            var snapshot = Empty();
            var bytes = BackupArchive.Encode(snapshot);
            var owners = new BackupFiles(
                BackupFolders.For(folder.FullName, OwnerUser.OwnerId),
                TimeProvider.System
            );
            var mine = new BackupFiles(BackupFolders.For(folder.FullName, member), TimeProvider.System);
            var theirs = new BackupFiles(BackupFolders.For(folder.FullName, other), TimeProvider.System);
            Assert.Equal(folder.FullName, BackupFolders.For(folder.FullName, OwnerUser.OwnerId));

            // A fresh member has an empty list, not an error, and the folder is private.
            Assert.Empty(mine.List(0, 20).Items);
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(Path.Combine(folder.FullName, "users", member.ToString("N")))
            );
            var id = await mine.Save(snapshot, bytes, "manual", default);
            Assert.Equal(id, Assert.Single(mine.List(0, 20).Items).Id);
            Assert.Empty(owners.List(0, 20).Items);
            Assert.Empty(theirs.List(0, 20).Items);

            // Another user cannot download or load an archive by its ID.
            Assert.Equal(
                404,
                (await Assert.ThrowsAsync<ApiErrorException>(() => owners.Download(id, default))).Status
            );
            Assert.Equal(
                404,
                (await Assert.ThrowsAsync<ApiErrorException>(() => theirs.Load(id, default))).Status
            );
            var ownerId = await owners.Save(snapshot, bytes, "manual", default);
            Assert.Equal(ownerId, Assert.Single(owners.List(0, 20).Items).Id);
            Assert.Equal(
                404,
                (await Assert.ThrowsAsync<ApiErrorException>(() => mine.Download(ownerId, default))).Status
            );

            // Removing a member removes their archives only.
            await new BackupEraser(folder.FullName).Erase(member, default);
            Assert.False(Directory.Exists(Path.Combine(folder.FullName, "users", member.ToString("N"))));
            Assert.Single(owners.List(0, 20).Items);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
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
    [InlineData("/api/planning/google-tasks")]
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
            await middleware.InvokeAsync(Signed("/api/mcp", OwnerUser.OwnerId), gate);
            using (gate.BeginBackup(other))
            {
                // The owner is restored on its own while a member is restored, and neither waits for the other.
                (await gate.BeginRestore(OwnerUser.OwnerId, default)).Dispose();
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
        using (await gate.BeginRestore(OwnerUser.OwnerId, default))
        {
            var anonymous = new DefaultHttpContext();
            anonymous.Request.Path = "/api/session";
            await middleware.InvokeAsync(anonymous, gate);
            await middleware.InvokeAsync(Signed("/api/mail/push", OwnerUser.OwnerId), gate);
            await middleware.InvokeAsync(Signed("/index.html", OwnerUser.OwnerId), gate);
        }
        Assert.Equal(3, served);
    }

    [Fact]
    public async Task ExistingBackupSummariesRemainReadableWithoutRetiredCounts()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var files = new BackupFiles(folder.FullName, TimeProvider.System);
            var snapshot = Empty();
            var id = await files.Save(snapshot, BackupArchive.Encode(snapshot), "manual", default);
            var index = Path.Combine(folder.FullName, id.ToString("N"), "summary.json");
            var current = await File.ReadAllTextAsync(index);
            Assert.Contains(",\"HasSettings\":false", current);
            current = current.Replace(",\"HasSettings\":false", "");
            Assert.DoesNotContain("Routines", current);
            Assert.DoesNotContain("Runs", current);
            var previous = current.Replace("\"Activity\":", "\"Routines\":2,\"Runs\":4,\"Activity\":");
            Assert.NotEqual(current, previous);
            await File.WriteAllTextAsync(index, previous);
            var listed = Assert.Single(files.List(0, 20).Items);
            Assert.Equal(id, listed.Id);
            Assert.False(listed.HasSettings);
            Assert.Equal(snapshot.CreatedUtc, (await files.Load(id, default)).CreatedUtc);

            var settings = new BackupSettings(
                new BackupMailSettings(null, null, null, false, null, "UTC"),
                new BackupOpenAiSettings("chatgpt", null, null, null, null)
            );
            var withSettings = snapshot with { Settings = settings };
            await files.Save(withSettings, BackupArchive.Encode(withSettings), "manual", default);
            Assert.Contains(files.List(0, 20).Items, item => item.HasSettings);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
