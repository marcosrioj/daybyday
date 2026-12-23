using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.FinishActivity;

// Closes the entry of a call, with what the call changed.
internal sealed record FinishActivityCommand(Guid Id, string Status, string Target, string Outcome)
    : IRequest<bool>;
