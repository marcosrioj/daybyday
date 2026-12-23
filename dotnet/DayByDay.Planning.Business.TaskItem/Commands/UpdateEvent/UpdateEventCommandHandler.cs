using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.EditEvent;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateEvent;

internal sealed class UpdateEventCommandHandler(ISender sender) : IRequestHandler<UpdateEventCommand, string>
{
    public async Task<string> Handle(UpdateEventCommand command, CancellationToken ct)
    {
        var request = command.Request;
        if (request.Id != command.Id || request.Recurrence != "none")
        {
            throw EventRules.Invalid(
                "recurrence",
                "Use recurrence none. Change a series with event_update scope series."
            );
        }
        _ = EventRules.Zone(request.Zone);
        var edit = new EditEventCommand(command.Id, request.Etag, EventEdit.From(request));
        return (await sender.Send(edit, ct)).Id;
    }
}
