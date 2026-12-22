using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;
using DayByDay.Knowledge.Business.Question.Commands.DeleteQuestion;
using DayByDay.Knowledge.Business.Question.Commands.DeleteTag;
using DayByDay.Knowledge.Business.Question.Commands.UndoQuestionChange;
using DayByDay.Knowledge.Business.Question.Commands.UpdateQuestion;
using DayByDay.Knowledge.Business.Question.Commands.UpdateTag;
using DayByDay.Knowledge.Business.Question.Persistence;
using DayByDay.Knowledge.Business.Question.Queries.GetQuestion;
using DayByDay.Knowledge.Business.Question.Queries.GetQuestionVersions;
using DayByDay.Knowledge.Business.Question.Queries.GetTag;
using DayByDay.Knowledge.Business.Question.Queries.ListQuestions;
using DayByDay.Knowledge.Business.Question.Queries.ListTags;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Service;

internal sealed class QuestionService(ISender sender, QuestionOperation? operation = null)
    : IQuestionService,
        IQuestionPatchService,
        IQuestionHistoryService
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

    private const string ItemHint = "An item is incomplete. Send every field that the tool names.";

    // A batch dispatches the single-record action once per item, in order. One failure never stops the others.
    public async Task<QuestionBatchResultDto[]> CreateBatch(
        QuestionBatchCreateItemDto[] items,
        string source,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Question.CreateBatch");
        var rows = BatchRules.Items(items);
        operation?.Begin();
        var results = new QuestionBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            try
            {
                var entry = rows[index]?.Entry
                    ?? throw ApiErrorException.Rejected("invalid_question", "items", ItemHint);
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
        operation?.Begin();
        var results = new QuestionBatchResultDto[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            Guid? id = rows[index]?.Id;
            try
            {
                var item = rows[index];
                if (item?.Entry == null)
                {
                    throw ApiErrorException.Rejected("invalid_question", "items", ItemHint);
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

    // A partial edit reads the question, applies the fields that were sent and saves through the same rules as an
    // update. The version the caller sends guards against a change made in between.
    public async Task<bool> Patch(Guid id, QuestionPatchDto patch, string source, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(patch);
        using var activity = FeatureTelemetry.Start("Question.Patch");
        var current = await sender.Send(new GetQuestionQuery(id), ct);
        if (patch.Version is not { } version)
        {
            throw ApiErrorException.Rejected(
                "invalid_question",
                "version",
                "Send the version of the question you read."
            );
        }
        var answer = patch.Has(nameof(QuestionPatchDto.Answer)) ? patch.Answer : current.Answer;
        if (patch.Has(nameof(QuestionPatchDto.AnswerAppend)) && !string.IsNullOrEmpty(patch.AnswerAppend))
        {
            answer = string.IsNullOrEmpty(answer) ? patch.AnswerAppend : answer + "\n" + patch.AnswerAppend;
        }
        var request = new QuestionUpdateRequestDto(
            patch.Has(nameof(QuestionPatchDto.Question)) ? patch.Question ?? "" : current.Question,
            answer,
            patch.Has(nameof(QuestionPatchDto.Tags)) ? patch.Tags ?? [] : current.Tags,
            version
        );
        return await sender.Send(new UpdateQuestionCommand(id, request, source), ct);
    }

    public async Task<QuestionVersionPageDto> Versions(
        Guid? questionId,
        int offset,
        int limit,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Question.Versions");
        return await sender.Send(new GetQuestionVersionsQuery(questionId, offset, limit), ct);
    }

    public async Task<QuestionUndoResultDto> Undo(Guid? questionId, Guid? operationId, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Question.Undo");
        var text = await sender.Send(new UndoQuestionChangeCommand(questionId, operationId), ct);
        var parts = text.Split('|');
        return new(
            Guid.Parse(parts[0]),
            parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToArray()
        );
    }
}
