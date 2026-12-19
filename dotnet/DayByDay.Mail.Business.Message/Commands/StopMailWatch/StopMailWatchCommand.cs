using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.StopMailWatch;

internal sealed record StopMailWatchCommand : IRequest<bool>;
