using DayByDay.Models.Security.Dtos.Session;
using MediatR;

namespace DayByDay.Security.Business.Session.Commands.AuthorizeGoogle;

public sealed record AuthorizeGoogleCommand(GoogleClientRequestDto Client, string Browser) : IRequest<string>;
