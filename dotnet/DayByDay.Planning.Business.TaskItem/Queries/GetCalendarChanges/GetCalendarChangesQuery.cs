using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetCalendarChanges;

public sealed record GetCalendarChangesQuery(DateTimeOffset SinceUtc) : IRequest<CalendarChangePageDto>;
