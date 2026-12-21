using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchCalendar;

public sealed record SearchCalendarQuery(CalendarQueryDto Filter) : IRequest<CalendarQueryPageDto>;
