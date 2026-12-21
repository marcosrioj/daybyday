using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.FindGoogleTask;

internal sealed class FindGoogleTaskQueryHandler(GoogleTasks tasks)
    : IRequestHandler<FindGoogleTaskQuery, GoogleTaskDto>
{
    public Task<GoogleTaskDto> Handle(FindGoogleTaskQuery request, CancellationToken ct) =>
        tasks.Find(request.Id, ct);
}
