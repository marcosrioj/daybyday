using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskOccurrences;

internal sealed class GetTaskOccurrencesQueryHandler(TaskStore store)
    : IRequestHandler<GetTaskOccurrencesQuery, TaskOccurrencePageDto>
{
    public Task<TaskOccurrencePageDto> Handle(GetTaskOccurrencesQuery request, CancellationToken ct) =>
        store.Occurrences(request.From, request.To, ct);
}
