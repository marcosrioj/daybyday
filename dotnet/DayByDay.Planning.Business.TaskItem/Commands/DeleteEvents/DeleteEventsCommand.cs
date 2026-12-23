using DayByDay.Models.Planning.Dtos.Calendar;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DeleteEvents;

internal sealed record DeleteEventsCommand(CalendarBatchDeleteItemDto[] Items)
    : IRequest<CalendarBatchResultDto[]>;
