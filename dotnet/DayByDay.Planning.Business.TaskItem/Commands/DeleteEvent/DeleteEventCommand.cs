using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteEvent;

internal sealed record DeleteEventCommand(string Id, string Etag) : IRequest<bool>;
