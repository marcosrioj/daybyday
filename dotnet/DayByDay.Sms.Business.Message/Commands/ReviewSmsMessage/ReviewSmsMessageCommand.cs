using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.ReviewSmsMessage;

public sealed record ReviewSmsMessageCommand(Guid Id) : IRequest<bool>;
