using MediatR;

namespace DayByDay.Security.Business.Session.Users.Commands.RemoveUser;

internal sealed record RemoveUserCommand(Guid Id) : IRequest<bool>;
