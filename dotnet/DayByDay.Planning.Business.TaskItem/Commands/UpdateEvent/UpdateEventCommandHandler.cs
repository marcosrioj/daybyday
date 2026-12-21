using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateEvent;

internal sealed class UpdateEventCommandHandler(EventStore store)
    : IRequestHandler<UpdateEventCommand, string>
{
    public Task<string> Handle(UpdateEventCommand request, CancellationToken ct) =>
        store.UpdateId(request.Id, request.Request, ct);
}
