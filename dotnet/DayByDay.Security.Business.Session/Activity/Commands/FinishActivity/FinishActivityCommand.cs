using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.FinishActivity;

// Others are changes of the same call that have an entry of their own.
internal sealed record FinishActivityCommand(
    Guid Id,
    string Status,
    string Target,
    string Outcome,
    string? ChangesJson,
    RecordedChange[] Others
) : IRequest<bool>;
