using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.SearchGoogleTasks;

public sealed record SearchGoogleTasksQuery(GoogleTaskQueryDto Filter) : IRequest<GoogleTaskQueryPageDto>;
