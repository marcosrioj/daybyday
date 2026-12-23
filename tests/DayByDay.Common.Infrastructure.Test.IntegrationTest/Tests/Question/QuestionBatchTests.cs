using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;
using DayByDay.Knowledge.Business.Question.Commands.CreateQuestions;
using DayByDay.Knowledge.Business.Question.Commands.UpdateQuestion;
using DayByDay.Knowledge.Business.Question.Commands.UpdateQuestions;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Question;

public sealed class QuestionBatchTests
{
    // Applies the real optimistic concurrency rule of an update to an in-memory store.
    private sealed class Sender : ISender
    {
        public Dictionary<Guid, int> Versions { get; } = [];
        public int Dispatched { get; private set; }

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken ct = default)
        {
            Dispatched++;
            object result;
            switch (request)
            {
                case UpdateQuestionCommand update:
                    if (!Versions.TryGetValue(update.Id, out var version))
                    {
                        throw new ApiErrorException("question_not_found", 404);
                    }
                    if (version != update.Request.Version)
                    {
                        throw ApiErrorException.Conflict;
                    }
                    if (update.Request.Question.Length > 500)
                    {
                        throw new ApiErrorException("invalid_question");
                    }
                    Versions[update.Id] = version + 1;
                    result = true;
                    break;
                case CreateQuestionCommand create:
                    var id = Guid.NewGuid();
                    Versions[id] = 1;
                    result = id;
                    break;
                default:
                    throw new NotSupportedException();
            }
            return Task.FromResult((TResponse)result);
        }

        public Task Send<TRequest>(TRequest request, CancellationToken ct = default)
            where TRequest : IRequest => throw new NotSupportedException();

        public Task<object?> Send(object request, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
            IStreamRequest<TResponse> request,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    // A batch outside a request has no response to name its operation in.
    private static QuestionOperation Outside() => new(new HttpContextAccessor());

    private static Task<QuestionBatchResultDto[]> Create(
        Sender sender,
        params QuestionBatchCreateItemDto[] items
    ) => new CreateQuestionsCommandHandler(sender, Outside()).Handle(new(items, "mcp"), default);

    private static Task<QuestionBatchResultDto[]> Update(
        Sender sender,
        params QuestionBatchUpdateItemDto[] items
    ) => new UpdateQuestionsCommandHandler(sender, Outside()).Handle(new(items, "mcp"), default);

    private static QuestionUpdateRequestDto Entry(int version, string question = "Q?") =>
        new(question, "Answer", [], version);

    [Fact]
    public async Task HundredUpdatesReportNewVersionsAndAVersionConflictFailsOnlyThatItem()
    {
        var sender = new Sender();
        var ids = Enumerable.Range(0, 100).Select(_ => Guid.NewGuid()).ToArray();
        foreach (var id in ids)
        {
            sender.Versions[id] = 3;
        }
        var items = ids.Select((id, index) => new QuestionBatchUpdateItemDto(id, Entry(index == 12 ? 2 : 3)))
            .ToArray();

        var results = await Update(sender, items);

        Assert.Equal(100, results.Length);
        Assert.Equal(ids, results.Select(result => result.Id!.Value));
        Assert.Equal(99, results.Count(result => result.Ok));
        Assert.All(results.Where(result => result.Ok), result => Assert.Equal(4, result.Version));
        var failed = Assert.Single(results, result => !result.Ok);
        Assert.Equal(12, failed.Index);
        Assert.Equal("VERSION_CONFLICT", failed.Error!.Code);
        Assert.Null(failed.Version);
        Assert.Equal(3, sender.Versions[ids[12]]);
        Assert.Equal(100, sender.Dispatched);
    }

    [Fact]
    public async Task ErrorsCarryStableCodesAndNothingStopsTheBatch()
    {
        var sender = new Sender();
        var known = Guid.NewGuid();
        sender.Versions[known] = 1;
        var results = await Update(
            sender,
            new(Guid.NewGuid(), Entry(1)),
            new(known, Entry(1, new string('q', 501))),
            new(known, null!),
            new(known, Entry(1))
        );
        Assert.Equal(
            ["NOT_FOUND", "VALIDATION_ERROR", "VALIDATION_ERROR", null],
            results.Select(r => r.Error?.Code)
        );
        Assert.True(results[3].Ok);
        Assert.Equal(2, results[3].Version);
    }

    [Fact]
    public async Task CreatesStartAtVersionOneAndABatchHasBounds()
    {
        var sender = new Sender();
        var created = await Create(sender, new(new("A?", null, [])), new(new("B?", "b", ["x"])));
        Assert.All(created, result => Assert.True(result.Ok && result.Version == 1 && result.Id != null));
        Assert.Equal(2, created.Select(result => result.Id).Distinct().Count());
        foreach (var count in new[] { 0, 101 })
        {
            var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
                Create(
                    sender,
                    Enumerable.Repeat(new QuestionBatchCreateItemDto(new("A?", null, [])), count).ToArray()
                )
            );
            Assert.Equal("invalid_batch", error.Message);
        }
    }
}
