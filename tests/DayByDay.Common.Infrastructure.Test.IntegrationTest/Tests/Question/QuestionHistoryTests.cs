using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Security.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Question;

// Questions over a real database: partial edits, history and undo, as for tasks and events. They work the same for a user
// whose questions are encrypted and for one who has no key yet.
public abstract class QuestionHistoryTests(PlanningDatabase database, bool encrypted)
{
    [Collection("planning")]
    public sealed class Encrypted(PlanningDatabase database) : QuestionHistoryTests(database, true);

    [Collection("planning")]
    public sealed class Plain(PlanningDatabase database) : QuestionHistoryTests(database, false);

    private static QuestionPatchDto Patch(int version, Action<QuestionPatchDto> fill)
    {
        var patch = new QuestionPatchDto { Version = version };
        fill(patch);
        return patch;
    }

    private ServiceProvider Services() =>
        new ServiceCollection()
            .AddSingleton(database.Source!)
            .AddSingleton<ICurrentUser>(new TestUser(Guid.NewGuid()))
            .AddSingleton<TimeProvider>(TimeProvider.System)
            .AddSingleton<IUserKeys>(new TestKeys(encrypted))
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

    [PlanningFact]
    public async Task APatchLeavesAbsentFieldsAppendsToTheAnswerAndNullReopens()
    {
        await using var services = Services();
        using var scope = services.CreateScope();
        var questions = scope.ServiceProvider.GetRequiredService<IQuestionService>();
        var patches = scope.ServiceProvider.GetRequiredService<IQuestionPatchService>();
        var title = "Where is the spare key " + Guid.NewGuid().ToString("N");
        var id = await questions.Create(new(title, "Under the pot.", ["home"]), "mcp", default);

        await patches.Patch(id, Patch(1, p => p.AnswerAppend = "Checked on Monday."), "mcp", default);
        var question = await questions.Get(id, default);
        Assert.Equal("Under the pot.\nChecked on Monday.", question.Answer);
        Assert.Equal(title, question.Question);
        Assert.Equal(["home"], question.Tags);
        Assert.Equal(2, question.Version);

        await patches.Patch(id, Patch(2, p => p.Tags = ["home", "keys"]), "mcp", default);
        Assert.Equal(["home", "keys"], (await questions.Get(id, default)).Tags);

        await patches.Patch(id, Patch(3, p => p.Answer = null), "mcp", default);
        var reopened = await questions.Get(id, default);
        Assert.Null(reopened.Answer);
        Assert.Equal(["home", "keys"], reopened.Tags);

        var stale = await Assert.ThrowsAsync<ApiErrorException>(() =>
            patches.Patch(id, Patch(1, p => p.Question = "Late"), "mcp", default)
        );
        Assert.Equal(409, stale.Status);
        await Assert.ThrowsAsync<ApiErrorException>(() =>
            patches.Patch(id, new QuestionPatchDto { Question = "No version" }, "mcp", default)
        );
    }

    [PlanningFact]
    public async Task HistoryRecordsEveryWriteAndUndoRestoresTextAndTags()
    {
        await using var services = Services();
        using var scope = services.CreateScope();
        var questions = scope.ServiceProvider.GetRequiredService<IQuestionService>();
        var history = scope.ServiceProvider.GetRequiredService<IQuestionHistoryService>();
        var id = await questions.Create(
            new("Original " + Guid.NewGuid().ToString("N"), "First", ["a", "b"]),
            "web",
            default
        );
        var original = await questions.Get(id, default);
        await questions.Update(id, new(original.Question + " edited", "Second", ["c"], 1), "mcp", default);

        var steps = (await history.Versions(id, 0, 20, default)).Versions;
        Assert.Equal(["update", "create"], steps.Select(step => step.Operation));
        Assert.Equal(["answer", "question", "tags"], steps[0].Fields.Order());
        Assert.Equal("mcp", steps[0].Source);

        var undone = await history.Undo(id, null, default);
        Assert.Equal([id], undone.Restored);
        var restored = await questions.Get(id, default);
        Assert.Equal(original.Question, restored.Question);
        Assert.Equal("First", restored.Answer);
        Assert.Equal(["a", "b"], restored.Tags);
        Assert.Equal(3, restored.Version);

        // Undoing the undo brings the edit back.
        await history.Undo(id, null, default);
        Assert.Equal("Second", (await questions.Get(id, default)).Answer);
    }

    [PlanningFact]
    public async Task UndoOfACreateRemovesTheQuestionAndUndoOfADeleteBringsItBack()
    {
        await using var services = Services();
        using var scope = services.CreateScope();
        var questions = scope.ServiceProvider.GetRequiredService<IQuestionService>();
        var history = scope.ServiceProvider.GetRequiredService<IQuestionHistoryService>();
        var id = await questions.Create(
            new("Disposable " + Guid.NewGuid().ToString("N"), "Keep me", ["temp"]),
            "mcp",
            default
        );

        await history.Undo(id, null, default);
        var missing = await Assert.ThrowsAsync<ApiErrorException>(() => questions.Get(id, default));
        Assert.Equal(404, missing.Status);

        await history.Undo(id, null, default);
        var back = await questions.Get(id, default);
        Assert.Equal("Keep me", back.Answer);
        Assert.Equal(["temp"], back.Tags);

        await questions.Delete(id, back.Version, default);
        await history.Undo(id, null, default);
        Assert.Equal("Keep me", (await questions.Get(id, default)).Answer);
    }

    [PlanningFact]
    public async Task ABatchThatChangesOneQuestionTwiceIsUndoneAsAWhole()
    {
        await using var services = Services();
        using var first = services.CreateScope();
        var title = "Twice " + Guid.NewGuid().ToString("N");
        var id = await first
            .ServiceProvider.GetRequiredService<IQuestionService>()
            .Create(new(title, "First", ["a"]), "mcp", default);

        using var second = services.CreateScope();
        var questions = second.ServiceProvider.GetRequiredService<IQuestionService>();
        var results = await questions.UpdateBatch(
            [new(id, new(title, "Second", ["b"], 1)), new(id, new(title, "Third", ["c"], 2))],
            "mcp",
            default
        );
        Assert.All(results, result => Assert.True(result.Ok));

        using var third = services.CreateScope();
        await third.ServiceProvider.GetRequiredService<IQuestionHistoryService>().Undo(id, null, default);
        var restored = await third.ServiceProvider.GetRequiredService<IQuestionService>().Get(id, default);
        Assert.Equal("First", restored.Answer);
        Assert.Equal(["a"], restored.Tags);
    }

    [PlanningFact]
    public async Task ABatchIsOneOperationAndAChangeAfterwardMakesTheUndoFailUntouched()
    {
        await using var services = Services();
        // Each request has its own scope, so only the batch shares one operation.
        async Task<T> Request<T>(Func<IServiceProvider, Task<T>> use)
        {
            using var scope = services.CreateScope();
            return await use(scope.ServiceProvider);
        }
        var questions = services.CreateScope().ServiceProvider.GetRequiredService<IQuestionService>();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var one = await questions.Create(new("One " + tag, "a", [tag]), "mcp", default);
        var two = await questions.Create(new("Two " + tag, "b", [tag]), "mcp", default);

        var results = await Request(p =>
            p.GetRequiredService<IQuestionService>()
                .UpdateBatch(
                    [
                        new(one, new("One " + tag, "a2", [tag], 1)),
                        new(two, new("Two " + tag, "b2", [tag], 1)),
                    ],
                    "mcp",
                    default
                )
        );
        Assert.All(results, result => Assert.True(result.Ok));
        var history = services.CreateScope().ServiceProvider.GetRequiredService<IQuestionHistoryService>();
        var steps = (await history.Versions(null, 0, 100, default))
            .Versions.Where(step => step.QuestionId == one || step.QuestionId == two)
            .ToArray();
        var batch = steps
            .Where(step => step.Operation == "update")
            .Select(step => step.OperationId)
            .Distinct();
        Assert.Single(batch);

        await Request(p =>
            p.GetRequiredService<IQuestionService>()
                .Update(one, new("One " + tag, "a3", [tag], 2), "web", default)
        );
        var conflict = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Request(p => p.GetRequiredService<IQuestionHistoryService>().Undo(null, batch.Single(), default))
        );
        Assert.Equal(409, conflict.Status);
        Assert.Equal(
            "b2",
            (await Request(p => p.GetRequiredService<IQuestionService>().Get(two, default))).Answer
        );
        Assert.Equal(
            "a3",
            (await Request(p => p.GetRequiredService<IQuestionService>().Get(one, default))).Answer
        );

        // Undoing the later edit first leaves the batch undoable again, as one operation over both questions.
        await Request(p => p.GetRequiredService<IQuestionHistoryService>().Undo(one, null, default));
        var undone = await Request(p =>
            p.GetRequiredService<IQuestionHistoryService>().Undo(two, null, default)
        );
        Assert.Equal(2, undone.Restored.Length);
        Assert.Equal(
            "a",
            (await Request(p => p.GetRequiredService<IQuestionService>().Get(one, default))).Answer
        );
        Assert.Equal(
            "b",
            (await Request(p => p.GetRequiredService<IQuestionService>().Get(two, default))).Answer
        );
    }
}
