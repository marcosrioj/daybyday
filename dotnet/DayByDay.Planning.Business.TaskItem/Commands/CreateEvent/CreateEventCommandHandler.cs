using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateEvent;

internal sealed class CreateEventCommandHandler(EventStore store)
    : IRequestHandler<CreateEventCommand, string>
{
    public Task<string> Handle(CreateEventCommand request, CancellationToken ct) =>
        store.Create(request.Request, ct);
}
