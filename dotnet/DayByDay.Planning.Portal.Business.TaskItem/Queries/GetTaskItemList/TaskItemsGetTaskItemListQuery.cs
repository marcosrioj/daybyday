using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Portal.Business.TaskItem.Queries.GetTaskItemList;

public sealed record TaskItemsGetTaskItemListQuery(int Offset, int Limit) : IRequest<TaskItemDto[]>;
