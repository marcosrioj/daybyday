using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.ResendSmsVerification;

public sealed record ResendSmsVerificationCommand(Guid Id) : IRequest<bool>;
