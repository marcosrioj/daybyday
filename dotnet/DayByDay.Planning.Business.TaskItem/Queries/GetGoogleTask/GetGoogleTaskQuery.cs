using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTask;

public sealed record GetGoogleTaskQuery(string Id, string ListId) : IRequest<GoogleTaskDto>;
