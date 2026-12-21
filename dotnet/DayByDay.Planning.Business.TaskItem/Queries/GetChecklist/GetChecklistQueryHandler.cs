using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetChecklist;

internal sealed class GetChecklistQueryHandler(TaskStore store)
    : IRequestHandler<GetChecklistQuery, ChecklistDto>
{
    public Task<ChecklistDto> Handle(GetChecklistQuery request, CancellationToken ct) =>
        store.Checklist(request.TaskId, ct);
}
