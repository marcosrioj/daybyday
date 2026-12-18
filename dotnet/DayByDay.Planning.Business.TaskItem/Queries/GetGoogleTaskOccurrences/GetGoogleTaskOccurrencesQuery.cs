using DayByDay.Models.Planning.Dtos.GoogleTask;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Queries.GetGoogleTaskOccurrences;

public sealed record GetGoogleTaskOccurrencesQuery(DateOnly From, DateOnly To)
    : IRequest<GoogleTaskOccurrencePageDto>;
