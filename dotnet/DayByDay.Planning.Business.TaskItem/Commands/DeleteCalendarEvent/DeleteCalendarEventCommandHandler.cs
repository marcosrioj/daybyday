using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteCalendarEvent;

internal sealed class DeleteCalendarEventCommandHandler(GoogleCalendar calendar)
    : IRequestHandler<DeleteCalendarEventCommand, bool>
{
    public Task<bool> Handle(DeleteCalendarEventCommand request, CancellationToken ct) =>
        calendar.Delete(request.Id, request.Etag, ct);
}
