using DayByDay.Models.Planning.Dtos.TaskItem;
using MediatR;

namespace DayByDay.Planning.Portal.Business.TaskItem.Queries.GetToday;

public sealed record TaskItemsGetTodayQuery : IRequest<TodayDto>;
