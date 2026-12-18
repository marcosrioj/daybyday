using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.UpdateCalendarEvent;

public sealed record UpdateCalendarEventCommand(string Id, CalendarUpdateRequestDto Event) : IRequest<string>;
