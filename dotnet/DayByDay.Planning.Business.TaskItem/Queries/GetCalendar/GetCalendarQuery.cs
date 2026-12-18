using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetCalendar;

public sealed record GetCalendarQuery(DateOnly From, DateOnly To, string Zone) : IRequest<CalendarPageDto>;
