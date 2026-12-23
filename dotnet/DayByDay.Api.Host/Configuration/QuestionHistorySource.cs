using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;

namespace DayByDay.Api.Host.Configuration;

// Shows question history in the shared history API with the same shape as tasks and events.
internal sealed class QuestionHistorySource(IQuestionHistoryService history) : IQuestionHistorySource
{
    private static Guid? Id(string field, string? value) =>
        string.IsNullOrEmpty(value) ? null
        : Guid.TryParse(value, out var id) ? id
        : throw ApiErrorException.Rejected("invalid_filter", field, "Use an ID from the question's history.");

    public async Task<RecordVersionPageDto> List(
        string? recordId,
        int offset,
        int limit,
        CancellationToken ct
    )
    {
        var page = await history.Versions(Id("recordId", recordId), offset, limit, ct);
        return new(
            page.Versions.Select(row => new RecordVersionDto(
                    row.Id.ToString("D"),
                    "question",
                    row.QuestionId.ToString("D"),
                    row.Version,
                    row.Operation,
                    row.OperationId.ToString("D"),
                    row.Source,
                    row.CreatedUtc,
                    row.Undone,
                    row.Fields,
                    row.Records,
                    row.Agent
                ))
                .ToArray(),
            page.HasMore
        );
    }

    public async Task<UndoResultDto> Undo(string? recordId, string? operation, CancellationToken ct)
    {
        var result = await history.Undo(Id("recordId", recordId), Id("operation", operation), ct);
        return new(result.Operation.ToString("D"), result.Restored.Select(id => id.ToString("D")).ToArray());
    }
}
