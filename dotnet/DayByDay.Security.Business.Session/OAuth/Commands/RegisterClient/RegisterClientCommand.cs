using DayByDay.Models.Security.Dtos.OAuth;
using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Commands.RegisterClient;

internal sealed record RegisterClientCommand(OAuthRegistrationDto Request) : IRequest<string>;
