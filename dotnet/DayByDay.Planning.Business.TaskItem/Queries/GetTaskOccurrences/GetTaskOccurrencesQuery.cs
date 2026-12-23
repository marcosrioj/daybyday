using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskOccurrences;

// Without a limit it reads every date in the range.
internal sealed record GetTaskOccurrencesQuery(DateOnly From, DateOnly To, int Offset = 0, int? Limit = null)
    : IRequest<TaskOccurrencePageDto>;
