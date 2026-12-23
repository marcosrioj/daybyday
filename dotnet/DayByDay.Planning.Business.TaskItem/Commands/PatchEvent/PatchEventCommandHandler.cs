using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.EditEvent;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.PatchEvent;

internal sealed class PatchEventCommandHandler(ISender sender) : IRequestHandler<PatchEventCommand, string>
{
    public async Task<string> Handle(PatchEventCommand command, CancellationToken ct)
    {
        var etag = command.Patch.Etag
            ?? throw EventRules.Invalid("etag", "Send the etag of the event you read.");
        var edit = new EditEventCommand(command.Id, etag, EventEdit.From(command.Patch));
        return (await sender.Send(edit, ct)).Etag;
    }
}
