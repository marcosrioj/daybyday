using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTask;

internal sealed class GetGoogleTaskQueryHandler(GoogleTasks tasks)
    : IRequestHandler<GetGoogleTaskQuery, GoogleTaskDto>
{
    public Task<GoogleTaskDto> Handle(GetGoogleTaskQuery request, CancellationToken ct) =>
        tasks.Get(request.Id, request.ListId, ct);
}
