using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.FindTask;

internal sealed record FindTaskQuery(string Id) : IRequest<GoogleTaskDto>;
