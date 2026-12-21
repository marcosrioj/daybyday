using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetEventChanges;

internal sealed record GetEventChangesQuery(DateTimeOffset SinceUtc) : IRequest<CalendarChangePageDto>;
