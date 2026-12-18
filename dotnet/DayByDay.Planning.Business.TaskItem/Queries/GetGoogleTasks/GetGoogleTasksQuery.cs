using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTasks;

public sealed record GetGoogleTasksQuery() : IRequest<GoogleTaskPageDto>;
