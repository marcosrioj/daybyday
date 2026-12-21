using DayByDay.Models.Security.Dtos.Activity;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Queries.GetActivity;

internal sealed record GetActivityQuery(
    int Offset,
    int Limit,
    string? Status,
    string? Action,
    string? Source,
    Guid? InteractionId,
    bool ChangesOnly,
    bool IncludeChanges,
    string? Target,
    string? Search = null
) : IRequest<ActivityPageDto>;
