using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Planning.Business.TaskItem.Google;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SetCalendarCompletion;

internal sealed class SetCalendarCompletionCommandHandler(GoogleCalendar calendar)
    : IRequestHandler<SetCalendarCompletionCommand, string>
{
    public Task<string> Handle(SetCalendarCompletionCommand request, CancellationToken ct) =>
        calendar.SetCompletion(request.Id, request.Request, ct);
}
