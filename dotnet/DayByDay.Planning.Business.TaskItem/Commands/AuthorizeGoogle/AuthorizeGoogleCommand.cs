using DayByDay.Models.Planning.Dtos.GoogleConnection;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.AuthorizeGoogle;

public sealed record AuthorizeGoogleCommand(GoogleAuthorizeRequestDto Request) : IRequest<string>;
