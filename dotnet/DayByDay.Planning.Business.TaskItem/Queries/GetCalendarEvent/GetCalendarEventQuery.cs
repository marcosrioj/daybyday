using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetCalendarEvent;

public sealed record GetCalendarEventQuery(string Id) : IRequest<CalendarEventDto>;
