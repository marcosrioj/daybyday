using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetOperationRecords;

internal sealed class GetOperationRecordsQueryHandler(HistoryStore store)
    : IRequestHandler<GetOperationRecordsQuery, string[]>
{
    public Task<string[]> Handle(GetOperationRecordsQuery request, CancellationToken ct) =>
        store.OperationRecords(request.OperationId, ct);
}
