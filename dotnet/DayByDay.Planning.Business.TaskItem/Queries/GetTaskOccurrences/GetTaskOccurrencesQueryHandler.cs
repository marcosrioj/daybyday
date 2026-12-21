using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskOccurrences;

internal sealed class GetTaskOccurrencesQueryHandler(TaskStore store)
    : IRequestHandler<GetTaskOccurrencesQuery, GoogleTaskOccurrencePageDto>
{
    public Task<GoogleTaskOccurrencePageDto> Handle(GetTaskOccurrencesQuery request, CancellationToken ct) =>
        store.Occurrences(request.From, request.To, ct);
}
