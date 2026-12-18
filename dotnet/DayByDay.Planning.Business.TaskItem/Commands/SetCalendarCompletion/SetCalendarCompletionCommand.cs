using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SetCalendarCompletion;

public sealed record SetCalendarCompletionCommand(string Id, CalendarCompletionRequestDto Request)
    : IRequest<string>;
