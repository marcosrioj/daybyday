using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateGoogleTask;

internal sealed class CreateGoogleTaskCommandHandler(GoogleTasks tasks)
    : IRequestHandler<CreateGoogleTaskCommand, string>
{
    public Task<string> Handle(CreateGoogleTaskCommand request, CancellationToken ct) =>
        tasks.Create(request.Request, ct);
}
