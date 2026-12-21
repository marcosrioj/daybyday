using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetTaskChanges;

internal sealed record GetTaskChangesQuery(DateTimeOffset SinceUtc) : IRequest<GoogleTaskChangePageDto>;
