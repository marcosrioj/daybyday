using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTaskChanges;

public sealed record GetGoogleTaskChangesQuery(DateTimeOffset SinceUtc) : IRequest<GoogleTaskChangePageDto>;
