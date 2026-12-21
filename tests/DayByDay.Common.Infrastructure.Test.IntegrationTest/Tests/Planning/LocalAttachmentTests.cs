using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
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
}
