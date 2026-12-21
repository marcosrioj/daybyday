using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateCalendarEvent;

internal sealed class UpdateCalendarEventCommandHandler(GoogleCalendar calendar)
    : IRequestHandler<UpdateCalendarEventCommand, string>
{
    public Task<string> Handle(UpdateCalendarEventCommand request, CancellationToken ct) =>
        calendar.Update(request.Id, request.Event, ct);
}
