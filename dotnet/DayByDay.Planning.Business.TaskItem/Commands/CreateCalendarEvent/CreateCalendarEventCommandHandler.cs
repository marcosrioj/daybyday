using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateCalendarEvent;

internal sealed class CreateCalendarEventCommandHandler(GoogleCalendar calendar)
    : IRequestHandler<CreateCalendarEventCommand, string>
{
    public Task<string> Handle(CreateCalendarEventCommand request, CancellationToken ct) =>
        calendar.Create(request.Event, ct);
}
