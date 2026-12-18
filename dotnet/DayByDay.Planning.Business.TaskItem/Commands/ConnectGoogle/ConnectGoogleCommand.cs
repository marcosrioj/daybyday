using DayByDay.Models.Planning.Dtos.GoogleConnection;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.ConnectGoogle;

public sealed record ConnectGoogleCommand(GoogleConnectRequestDto Request) : IRequest<bool>;
