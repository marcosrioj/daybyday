using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchTasks;

internal sealed record SearchTasksQuery(GoogleTaskQueryDto Filter) : IRequest<GoogleTaskQueryPageDto>;
