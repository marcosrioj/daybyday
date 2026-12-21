using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.FindGoogleTask;

public sealed record FindGoogleTaskQuery(string Id) : IRequest<GoogleTaskDto>;
