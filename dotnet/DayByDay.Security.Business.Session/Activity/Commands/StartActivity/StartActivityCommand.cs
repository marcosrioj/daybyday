using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.StartActivity;

// Opens the entry of a call. What the call changes from here on is saved when it finishes.
internal sealed record StartActivityCommand(string Action, string Target, string Detail, string Source)
    : IRequest<Guid>;
