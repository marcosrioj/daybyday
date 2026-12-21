using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.SetEventCompletion;

internal sealed record SetEventCompletionCommand(string Id, CalendarCompletionRequestDto Request)
    : IRequest<string>;
