using DayByDay.Messages.Business.Conversation.Sms.Provider;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.AcceptSms;

// Takes one message that arrived. The provider, a simulation and the look for lost messages all come here, so the same
// message counts once however often and by whatever way it comes.
internal sealed record AcceptSmsCommand(InboundSms Message) : IRequest<bool>;
