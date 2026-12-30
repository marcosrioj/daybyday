using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.CheckSmsVerification;

// True when the phone is connected, and false when the code is wrong.
public sealed record CheckSmsVerificationCommand(Guid Id, string Code, string Zone) : IRequest<bool>
{
    // The code never reaches a log, not even through the name of the request.
    public override string ToString() => nameof(CheckSmsVerificationCommand);
}
