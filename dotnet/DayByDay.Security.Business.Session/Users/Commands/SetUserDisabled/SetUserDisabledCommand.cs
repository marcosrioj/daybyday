using MediatR;

namespace DayByDay.Security.Business.Session.Users.Commands.SetUserDisabled;

internal sealed record SetUserDisabledCommand(Guid Id, bool Disabled) : IRequest<bool>;
