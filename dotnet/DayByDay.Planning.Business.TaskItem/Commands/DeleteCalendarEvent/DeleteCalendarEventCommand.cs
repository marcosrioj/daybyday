using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteCalendarEvent;

public sealed record DeleteCalendarEventCommand(string Id, string Etag) : IRequest<bool>;
