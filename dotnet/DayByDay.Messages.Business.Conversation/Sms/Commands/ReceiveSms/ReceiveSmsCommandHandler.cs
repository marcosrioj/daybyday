using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Sms.Commands.AcceptSms;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ReceiveSms;

// The provider reports a message. Its signature, account and messaging service are checked before anything is read or
// saved, so a forged request changes nothing.
internal sealed class ReceiveSmsCommandHandler(ISmsSignals signals, ISender sender)
    : IRequestHandler<ReceiveSmsCommand, bool>
{
    public async Task<bool> Handle(ReceiveSmsCommand command, CancellationToken ct)
    {
        var message = signals.ReadInbound(command.Callback);
        return message.ServiceId == null
            ? throw ApiErrorException.Denied
            : await sender.Send(new AcceptSmsCommand(message), ct);
    }
}
