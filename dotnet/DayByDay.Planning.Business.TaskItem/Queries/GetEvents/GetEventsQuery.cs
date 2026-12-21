using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetEvents;

internal sealed record GetEventsQuery(DateOnly From, DateOnly To, string Zone) : IRequest<CalendarPageDto>;
