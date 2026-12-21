using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateEvent;

internal sealed record CreateEventCommand(CalendarCreateRequestDto Request) : IRequest<string>;
