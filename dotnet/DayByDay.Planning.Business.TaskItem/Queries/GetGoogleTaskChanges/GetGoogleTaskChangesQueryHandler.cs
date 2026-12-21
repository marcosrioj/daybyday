using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTaskChanges;

internal sealed class GetGoogleTaskChangesQueryHandler(GoogleTasks tasks)
    : IRequestHandler<GetGoogleTaskChangesQuery, GoogleTaskChangePageDto>
{
    public Task<GoogleTaskChangePageDto> Handle(GetGoogleTaskChangesQuery request, CancellationToken ct) =>
        tasks.Changes(request.SinceUtc, ct);
}
