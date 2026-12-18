using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.CreateCalendarEvent;

public sealed record CreateCalendarEventCommand(CalendarCreateRequestDto Event) : IRequest<string>;
