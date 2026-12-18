using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.FinishActivity;

internal sealed record FinishActivityCommand(
    Guid Id,
    string Status,
    string Target,
    string Outcome,
    string? ChangesJson
) : IRequest<bool>;
