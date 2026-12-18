using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTasks;

internal sealed class GetGoogleTasksQueryHandler(GoogleTasks tasks)
    : IRequestHandler<GetGoogleTasksQuery, GoogleTaskPageDto>
{
    public Task<GoogleTaskPageDto> Handle(GetGoogleTasksQuery request, CancellationToken ct) =>
        tasks.List(ct);
}
