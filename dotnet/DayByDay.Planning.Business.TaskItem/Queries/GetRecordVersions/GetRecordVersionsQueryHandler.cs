using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetRecordVersions;

internal sealed class GetRecordVersionsQueryHandler(HistoryStore store)
    : IRequestHandler<GetRecordVersionsQuery, RecordVersionPageDto>
{
    public Task<RecordVersionPageDto> Handle(GetRecordVersionsQuery request, CancellationToken ct) =>
        store.List(request.Kind, request.RecordId, request.Offset, request.Limit, ct);
}
