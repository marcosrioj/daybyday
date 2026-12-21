using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;
using DayByDay.Knowledge.Business.Question.Commands.DeleteQuestion;
using DayByDay.Knowledge.Business.Question.Commands.DeleteTag;
using DayByDay.Knowledge.Business.Question.Commands.UpdateQuestion;
using DayByDay.Knowledge.Business.Question.Commands.UpdateTag;
using DayByDay.Knowledge.Business.Question.Queries.GetQuestion;
using DayByDay.Knowledge.Business.Question.Queries.GetTag;
using DayByDay.Knowledge.Business.Question.Queries.ListQuestions;
using DayByDay.Knowledge.Business.Question.Queries.ListTags;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Service;

internal sealed class QuestionService(ISender sender) : IQuestionService
{
    public async Task<QuestionPageDto> List(
        string? search,
        string? tag,
        bool unanswered,
        int offset,
        int limit,
        CancellationToken ct,
        Guid? tagId = null,
        DateTimeOffset? updatedFrom = null,
        DateTimeOffset? updatedBefore = null,
        string? sort = null,
        bool ignoreAccents = false
    )
    {
        using var activity = FeatureTelemetry.Start("Question.List");
        return await sender.Send(
            new ListQuestionsQuery(
                search,
                tag,
                unanswered,
                offset,
                limit,
                tagId,
                updatedFrom,
                updatedBefore,
                sort,
                ignoreAccents
            ),
            ct
        );
    }

    public async Task<QuestionTagPageDto> Tags(
        string? search,
        int offset,
        int limit,
        CancellationToken ct,
        string? sort = null
    )
    {
        using var activity = FeatureTelemetry.Start("Question.Tags");
        return await sender.Send(new ListTagsQuery(search, offset, limit, sort), ct);
    }

    public async Task<QuestionTagDetailDto> GetTag(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Question.GetTag");
        return await sender.Send(new GetTagQuery(id), ct);
    }

    public async Task<bool> UpdateTag(
        Guid id,
        QuestionTagUpdateRequestDto request,
        string source,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Question.UpdateTag");
        return await sender.Send(new UpdateTagCommand(id, request, source), ct);
    }

    public async Task<bool> DeleteTag(Guid id, string revision, string source, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Question.DeleteTag");
        return await sender.Send(new DeleteTagCommand(id, revision, source), ct);
    }

    public async Task<QuestionDto> Get(Guid id, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Question.Get");
        return await sender.Send(new GetQuestionQuery(id), ct);
    }

    public async Task<Guid> Create(QuestionCreateRequestDto request, string source, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Question.Create");
        return await sender.Send(new CreateQuestionCommand(request, source), ct);
    }

    public async Task<bool> Update(
        Guid id,
        QuestionUpdateRequestDto request,
        string source,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Question.Update");
        return await sender.Send(new UpdateQuestionCommand(id, request, source), ct);
    }

    // A batch dispatches the single-record action once per item, in order. One failure never stops the others.
    public async Task<QuestionBatchResultDto[]> CreateBatch(
        QuestionBatchCreateItemDto[] items,
        string source,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Question.CreateBatch");
        var rows = BatchRules.Items(items);
        var results = new QuestionBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            try
            {
                var entry = rows[index]?.Entry ?? throw new ApiErrorException("invalid_question");
                var id = await sender.Send(new CreateQuestionCommand(entry, source), ct);
                results[index] = new(index, id, true, 1);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                results[index] = Failed(index, null, error);
            }
        }
        return results;
    }

    public async Task<QuestionBatchResultDto[]> UpdateBatch(
        QuestionBatchUpdateItemDto[] items,
        string source,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Question.UpdateBatch");
        var rows = BatchRules.Items(items);
        var results = new QuestionBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            Guid? id = rows[index]?.Id;
            try
            {
                var item = rows[index];
                if (item?.Entry == null)
                {
                    throw new ApiErrorException("invalid_question");
                }
                await sender.Send(new UpdateQuestionCommand(item.Id, item.Entry, source), ct);
                results[index] = new(index, item.Id, true, item.Entry.Version + 1);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                results[index] = Failed(index, id, error);
            }
        }
        return results;
    }

    private static QuestionBatchResultDto Failed(int index, Guid? id, Exception error)
    {
        var body = ApiErrorCatalog.Describe(error, ApiErrorCatalog.VersionConflict);
        return new(index, id, false, null, new(body.Code, body.Message, body.Details));
    }

    public async Task<bool> Delete(Guid id, int version, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Question.Delete");
        return await sender.Send(new DeleteQuestionCommand(id, version), ct);
    }
}
