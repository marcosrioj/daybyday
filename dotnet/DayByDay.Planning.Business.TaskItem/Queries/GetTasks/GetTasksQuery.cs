using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTasks;

internal sealed record GetTasksQuery() : IRequest<GoogleTaskPageDto>;
