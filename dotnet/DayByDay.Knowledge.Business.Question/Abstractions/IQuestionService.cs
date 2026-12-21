using DayByDay.Models.Knowledge.Dtos.Question;

namespace DayByDay.Knowledge.Business.Question.Abstractions;

public interface IQuestionService
{
    Task<QuestionPageDto> List(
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
    );

    Task<QuestionTagPageDto> Tags(
        string? search,
        int offset,
        int limit,
        CancellationToken ct,
        string? sort = null
    );

    Task<QuestionTagDetailDto> GetTag(Guid id, CancellationToken ct);

    Task<bool> UpdateTag(Guid id, QuestionTagUpdateRequestDto request, string source, CancellationToken ct);

    Task<bool> DeleteTag(Guid id, string revision, string source, CancellationToken ct);

    Task<QuestionDto> Get(Guid id, CancellationToken ct);

    Task<Guid> Create(QuestionCreateRequestDto request, string source, CancellationToken ct);

    Task<bool> Update(Guid id, QuestionUpdateRequestDto request, string source, CancellationToken ct);

    Task<QuestionBatchResultDto[]> CreateBatch(
        QuestionBatchCreateItemDto[] items,
        string source,
        CancellationToken ct
    );

    Task<QuestionBatchResultDto[]> UpdateBatch(
        QuestionBatchUpdateItemDto[] items,
        string source,
        CancellationToken ct
    );

    Task<bool> Delete(Guid id, int version, CancellationToken ct);
}
