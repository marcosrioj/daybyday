using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskItemHistory;

public sealed record TaskItemsGetTaskItemHistoryQuery(Guid Id) : IRequest<TaskItemDto[]>;
