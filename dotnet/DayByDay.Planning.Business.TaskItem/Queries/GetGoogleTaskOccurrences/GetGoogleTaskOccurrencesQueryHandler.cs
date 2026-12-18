using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTaskOccurrences;

internal sealed class GetGoogleTaskOccurrencesQueryHandler(GoogleTaskOccurrences tasks)
    : IRequestHandler<GetGoogleTaskOccurrencesQuery, GoogleTaskOccurrencePageDto>
{
    public Task<GoogleTaskOccurrencePageDto> Handle(
        GetGoogleTaskOccurrencesQuery request,
        CancellationToken ct
    ) => tasks.List(request.From, request.To, ct);
}
