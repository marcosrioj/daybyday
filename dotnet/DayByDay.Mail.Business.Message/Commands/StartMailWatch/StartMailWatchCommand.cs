using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.StartMailWatch;

internal sealed record StartMailWatchCommand : IRequest<bool>;
