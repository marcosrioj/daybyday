using DayByDay.Planning.Business.TaskItem.Commands.EditTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateTask;

internal sealed class UpdateTaskCommandHandler(ISender sender) : IRequestHandler<UpdateTaskCommand, string>
{
    public async Task<string> Handle(UpdateTaskCommand command, CancellationToken ct)
    {
        var edit = new EditTaskCommand(command.Id, command.Request.Etag, TaskEdit.From(command.Request));
        return (await sender.Send(edit, ct)).Id;
    }
}
