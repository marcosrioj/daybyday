using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Commands.CreateQuestion;
using DayByDay.Knowledge.Business.Question.Commands.CreateQuestions;
using DayByDay.Knowledge.Business.Question.Commands.DeleteQuestion;
using DayByDay.Knowledge.Business.Question.Commands.DeleteTag;
using DayByDay.Knowledge.Business.Question.Commands.PatchQuestion;
using DayByDay.Knowledge.Business.Question.Commands.UndoQuestionChange;
using DayByDay.Knowledge.Business.Question.Commands.UpdateQuestion;
using DayByDay.Knowledge.Business.Question.Commands.UpdateQuestions;
using DayByDay.Knowledge.Business.Question.Commands.UpdateTag;
using DayByDay.Knowledge.Business.Question.Queries.GetQuestion;
using DayByDay.Knowledge.Business.Question.Queries.GetQuestionVersions;
using DayByDay.Knowledge.Business.Question.Queries.GetTag;
using DayByDay.Knowledge.Business.Question.Queries.ListQuestions;
using DayByDay.Knowledge.Business.Question.Queries.ListTags;
using DayByDay.Models.Knowledge.Dtos.Question;
using MediatR;

namespace DayByDay.Knowledge.Business.Question.Service;

internal sealed class QuestionService(ISender sender)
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

    public async Task<QuestionBatchResultDto[]> CreateBatch(
        QuestionBatchCreateItemDto[] items,
        string source,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Question.CreateBatch");
        return await sender.Send(new CreateQuestionsCommand(items, source), ct);
    }

    public async Task<QuestionBatchResultDto[]> UpdateBatch(
        QuestionBatchUpdateItemDto[] items,
        string source,
        CancellationToken ct
    )
    {
        using var activity = FeatureTelemetry.Start("Question.UpdateBatch");
        return await sender.Send(new UpdateQuestionsCommand(items, source), ct);
    }

    public async Task<bool> Delete(Guid id, int version, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Question.Delete");
        return await sender.Send(new DeleteQuestionCommand(id, version), ct);
    }

    public async Task<bool> Patch(Guid id, QuestionPatchDto patch, string source, CancellationToken ct)
    {
        using var activity = FeatureTelemetry.Start("Question.Patch");
        return await sender.Send(new PatchQuestionCommand(id, patch, source), ct);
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
        return await sender.Send(new UndoQuestionChangeCommand(questionId, operationId), ct);
    }
}
