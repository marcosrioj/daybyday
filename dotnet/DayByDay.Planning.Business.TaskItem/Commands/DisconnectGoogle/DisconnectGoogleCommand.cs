using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.DisconnectGoogle;

public sealed record DisconnectGoogleCommand() : IRequest<bool>;
