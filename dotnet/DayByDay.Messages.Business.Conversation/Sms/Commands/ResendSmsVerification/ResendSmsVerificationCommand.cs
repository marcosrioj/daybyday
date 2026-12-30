using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ResendSmsVerification;

public sealed record ResendSmsVerificationCommand(Guid Id) : IRequest<bool>;
