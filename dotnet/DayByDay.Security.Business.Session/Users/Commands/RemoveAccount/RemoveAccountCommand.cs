using DayByDay.Models.Security.Dtos.Users;
using MediatR;

namespace DayByDay.Security.Business.Session.Users.Commands.RemoveAccount;

internal sealed record RemoveAccountCommand(AccountRemovalRequestDto Request) : IRequest<bool>;
