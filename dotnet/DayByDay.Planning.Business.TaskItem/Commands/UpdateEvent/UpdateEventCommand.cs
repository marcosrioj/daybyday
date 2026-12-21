using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateEvent;

internal sealed record UpdateEventCommand(string Id, CalendarUpdateRequestDto Request) : IRequest<string>;
