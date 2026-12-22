using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Planning.Common.Persistence.Storage;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

[Collection("planning")]
public sealed class LocalAttachmentTests(PlanningDatabase database)
{
    private static async Task<GoogleTaskDto> Make(PlanningHarness h) =>
        await h.Tasks.Find(await h.Tasks.Create(new("@default", "Taxes", "", null, false), default), default);

    private static IAttachmentService Files(PlanningHarness h) => h.Get<IAttachmentService>();

    [PlanningFact]
    public async Task AFileRoundTripsWithItsHashAndShowsInTheCount()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var id = await Files(h).Add("task", task.Id, new("notes.txt", Text: "Receipts for 2026"), default);

        var list = await Files(h).List("task", task.Id, default);
        var file = Assert.Single(list);
        Assert.Equal(id, file.Id);
        Assert.Equal("text/plain; charset=utf-8", file.ContentType);
        Assert.Equal(
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("Receipts for 2026"))),
            file.Sha256
        );
        Assert.Equal(1, (await h.Tasks.Find(task.Id, default)).AttachmentCount);

        var content = await Files(h).Read(id, default);
        Assert.Equal(
            "Receipts for 2026",
            Encoding.UTF8.GetString(Convert.FromBase64String(content.ContentBase64))
        );

        var binary = await Files(h)
            .Add(
                "task",
                task.Id,
                new("scan.pdf", "application/pdf", ContentBase64: Convert.ToBase64String([1, 2, 3])),
                default
            );
        Assert.Equal(3, (await Files(h).Read(binary, default)).Attachment.SizeBytes);

        Assert.True(await Files(h).Delete(id, default));
        Assert.Single(await Files(h).List("task", task.Id, default));
        var gone = await Assert.ThrowsAsync<ApiErrorException>(() => Files(h).Read(id, default));
        Assert.Equal(404, gone.Status);
    }

    [PlanningFact]
    public async Task InvalidFilesAreRejected()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var files = Files(h);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            files.Add("task", task.Id, new("../x.txt", Text: "a"), default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() => files.Add("task", task.Id, new("a.txt"), default));
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            files.Add("task", task.Id, new("a.txt", Text: "a", ContentBase64: "YQ=="), default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            files.Add("task", task.Id, new("a.txt", ContentBase64: "***"), default)
        );
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            files.Add("task", task.Id, new("a.txt", Text: ""), default)
        );
        var big = Convert.ToBase64String(new byte[10 * 1024 * 1024 + 1]);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            files.Add("task", task.Id, new("big.bin", ContentBase64: big), default)
        );
        var exact = Convert.ToBase64String(new byte[10 * 1024 * 1024]);
        Assert.NotEmpty(await files.Add("task", task.Id, new("exact.bin", ContentBase64: exact), default));
    }

    [PlanningFact]
    public async Task ARecordHoldsAtMostTwentyFilesAndQuestionsNeedAnOwnerLookup()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        for (var index = 0; index < 20; index++)
        {
            await Files(h).Add("task", task.Id, new($"f{index}.txt", Text: "x"), default);
        }
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            Files(h).Add("task", task.Id, new("extra.txt", Text: "x"), default)
        );
        var question = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Files(h).Add("question", Guid.NewGuid().ToString(), new("a.txt", Text: "x"), default)
        );
        Assert.Equal("question_missing", question.Message);
    }

    [PlanningFact]
    public async Task FilesAreHiddenFromOtherUsers()
    {
        using var owner = new PlanningHarness(database.Source!);
        var task = await Make(owner);
        var id = await Files(owner).Add("task", task.Id, new("secret.txt", Text: "private"), default);
        using var other = new PlanningHarness(database.Source!);
        await Assert.ThrowsAsync<ApiErrorException>(() => Files(other).Read(id, default));
        await Assert.ThrowsAsync<ApiErrorException>(() => Files(other).List("task", task.Id, default));
        await Assert.ThrowsAsync<ApiErrorException>(() => Files(other).Delete(id, default));
    }

    [PlanningFact]
    public async Task EventAttachmentsWork()
    {
        using var h = new PlanningHarness(database.Source!);
        var created = await h.Calendar.Create(
            new(
                Guid.NewGuid().ToString("N"),
                "Dentist",
                "",
                "America/Toronto",
                DueDate: new DateOnly(2026, 12, 22)
            ),
            default
        );
        var id = await Files(h).Add("event", created, new("referral.txt", Text: "Referral"), default);
        Assert.Equal("event", Assert.Single(await Files(h).List("event", created, default)).Kind);
        Assert.True(await Files(h).Delete(id, default));
    }

    [PlanningFact]
    public async Task TheBytesLiveInTheObjectStoreAndTheRowKeepsOnlyItsKey()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var id = await Files(h)
            .Add("task", task.Id, new("notes.txt", Text: "Stored outside the database"), default);

        var key = AttachmentKeys.For(h.User.UserId, Guid.Parse(id));
        Assert.Equal(
            "Stored outside the database",
            Encoding.UTF8.GetString((await h.Store.Get(key, default))!)
        );
        await using var db = h.Db();
        var row = await db.Attachments.AsNoTracking().SingleAsync(item => item.Id == Guid.Parse(id));
        Assert.Equal(key, row.StorageKey);
        Assert.Null(row.Content);

        // Deleting the row deletes the stored file, and a file nobody names can be swept.
        Assert.True(await Files(h).Delete(id, default));
        Assert.Null(await h.Store.Get(key, default));
    }

    [PlanningFact]
    public async Task AFailedSaveLeavesNoFileAndAStoreThatIsDownNeverLosesTheRow()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var id = await Files(h).Add("task", task.Id, new("a.txt", Text: "kept"), default);

        // The store is down: nothing is saved, and the list still shows only the first file.
        h.Store.Down = true;
        var failed = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Files(h).Add("task", task.Id, new("b.txt", Text: "lost"), default)
        );
        Assert.Equal(503, failed.Status);
        var read = await Assert.ThrowsAsync<ApiErrorException>(() => Files(h).Read(id, default));
        Assert.Equal("storage_unavailable", read.Message);
        h.Store.Down = false;
        Assert.Equal(id, Assert.Single(await Files(h).List("task", task.Id, default)).Id);

        // A file that was changed in the store is reported, never returned as the original.
        await h.Store.Put(
            AttachmentKeys.For(h.User.UserId, Guid.Parse(id)),
            "tampered"u8.ToArray(),
            null,
            default
        );
        var changed = await Assert.ThrowsAsync<ApiErrorException>(() => Files(h).Read(id, default));
        Assert.Equal(("attachment_unavailable", 503), (changed.Message, changed.Status));
    }

    [PlanningFact]
    public async Task AnAttachmentSavedBeforeTheStoreIsReadFromTheDatabaseUntilItIsMoved()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var content = "Written before the store"u8.ToArray();
        var legacy = Guid.NewGuid();
        await using (var db = h.Db())
        {
            db.Attachments.Add(
                new AttachmentEntry
                {
                    Id = legacy,
                    UserId = h.User.UserId,
                    OwnerKind = "task",
                    OwnerId = Guid.Parse(task.Id),
                    FileName = "old.txt",
                    ContentType = "text/plain",
                    SizeBytes = content.Length,
                    Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
                    Content = content,
                    CreatedUtc = h.Clock.Now,
                }
            );
            await db.SaveChangesAsync();
        }
        Assert.Equal(
            content,
            Convert.FromBase64String((await Files(h).Read(legacy.ToString("D"), default)).ContentBase64)
        );

        var area = new AttachmentArea(h.Get<IDbContextFactory<PlanningDbContext>>(), h.Store);
        var before = (await area.Report(default));
        Assert.True(before.Pending >= 1);
        Assert.True(before.PendingBytes >= content.Length);

        Assert.True(await area.Move(default) >= 1);
        var after = await area.Report(default);
        Assert.Equal(0, after.Pending);
        await using (var db = h.Db())
        {
            var row = await db.Attachments.AsNoTracking().SingleAsync(item => item.Id == legacy);
            Assert.Equal(AttachmentKeys.For(h.User.UserId, legacy), row.StorageKey);
            Assert.Null(row.Content);
        }
        Assert.Equal(
            content,
            Convert.FromBase64String((await Files(h).Read(legacy.ToString("D"), default)).ContentBase64)
        );
        // Moving again finds nothing to do.
        Assert.Equal(0, await area.Move(default));
    }

    [PlanningFact]
    public async Task TheStorageCheckFindsAndSweepsFilesThatNoRowNames()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var id = await Files(h).Add("task", task.Id, new("a.txt", Text: "named"), default);
        var stray = AttachmentKeys.For(h.User.UserId, Guid.NewGuid());
        await h.Store.Put(stray, new byte[] { 1, 2, 3 }, null, default);

        var area = new AttachmentArea(h.Get<IDbContextFactory<PlanningDbContext>>(), h.Store);
        Assert.True((await area.Report(default)).Unreferenced >= 1);
        Assert.True(await area.Sweep(default) >= 1);
        Assert.Null(await h.Store.Get(stray, default));
        Assert.Equal(id, Assert.Single(await Files(h).List("task", task.Id, default)).Id);
        Assert.NotNull(await h.Store.Get(AttachmentKeys.For(h.User.UserId, Guid.Parse(id)), default));
    }

    [PlanningFact]
    public async Task RemovingAUserAlsoRemovesTheirStoredFiles()
    {
        using var h = new PlanningHarness(database.Source!);
        var task = await Make(h);
        var id = await Files(h).Add("task", task.Id, new("a.txt", Text: "mine"), default);
        using var other = new PlanningHarness(database.Source!);
        var otherTask = await Make(other);
        var otherId = await Files(other).Add("task", otherTask.Id, new("b.txt", Text: "theirs"), default);
        // The two harnesses have their own stores, so share one to prove a prefix is removed for one user only.
        var shared = h.Store;
        await shared.Put(
            AttachmentKeys.For(other.User.UserId, Guid.Parse(otherId)),
            new byte[] { 9 },
            null,
            default
        );

        await new PlanningEraser(h.Get<IDbContextFactory<PlanningDbContext>>(), shared).Erase(
            h.User.UserId,
            default
        );
        Assert.Empty(await shared.List(AttachmentKeys.Prefix(h.User.UserId), default));
        Assert.Single(await shared.List(AttachmentKeys.Prefix(other.User.UserId), default));
        Assert.NotEmpty(id);
    }
}
