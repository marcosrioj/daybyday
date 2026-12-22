using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskOccurrences;

internal sealed record GetTaskOccurrencesQuery(DateOnly From, DateOnly To) : IRequest<TaskOccurrencePageDto>;
