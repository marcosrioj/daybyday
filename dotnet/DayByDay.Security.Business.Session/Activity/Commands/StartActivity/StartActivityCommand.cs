using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.StartActivity;

internal sealed record StartActivityCommand(string Action, string Target, string Detail, string Source)
    : IRequest<Guid>;
