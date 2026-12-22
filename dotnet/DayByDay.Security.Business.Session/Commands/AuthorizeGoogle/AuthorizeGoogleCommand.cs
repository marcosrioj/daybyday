using DayByDay.Models.Security.Dtos.Session;
using DayByDay.Security.Business.Session.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.AuthorizeGoogle;

public sealed record AuthorizeGoogleCommand(
    GoogleConnectRequestDto Request,
    string Browser,
    string Origin,
    GooglePurpose Purpose,
    string? ReturnTo
) : IRequest<string>;
