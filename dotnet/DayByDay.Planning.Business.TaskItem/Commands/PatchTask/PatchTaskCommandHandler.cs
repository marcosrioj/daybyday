using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.EditTask;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PatchTask;

internal sealed class PatchTaskCommandHandler(ISender sender) : IRequestHandler<PatchTaskCommand, string>
{
    public async Task<string> Handle(PatchTaskCommand command, CancellationToken ct)
    {
        var etag = command.Patch.Etag
            ?? throw TaskRules.Invalid("etag", "Send the etag of the task you read.");
        return (
            await sender.Send(new EditTaskCommand(command.Id, etag, TaskEdit.From(command.Patch)), ct)
        ).Etag;
    }
}
