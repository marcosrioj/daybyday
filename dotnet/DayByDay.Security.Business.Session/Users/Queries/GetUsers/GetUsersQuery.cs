using DayByDay.Models.Security.Dtos.Users;
using MediatR;

namespace DayByDay.Security.Business.Session.Users.Queries.GetUsers;

internal sealed record GetUsersQuery : IRequest<UserPageDto>;
