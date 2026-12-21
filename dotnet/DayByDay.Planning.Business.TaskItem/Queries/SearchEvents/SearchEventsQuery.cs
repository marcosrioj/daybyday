using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchEvents;

internal sealed record SearchEventsQuery(CalendarQueryDto Filter) : IRequest<CalendarQueryPageDto>;
