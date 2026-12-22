using MediatR;

namespace DayByDay.Security.Business.Session.Users.Commands.SetUserRole;

internal sealed record SetUserRoleCommand(Guid Id, string Role) : IRequest<bool>;
