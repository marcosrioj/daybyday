using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetEvent;

internal sealed record GetEventQuery(string Id) : IRequest<CalendarEventDto>;
