using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.CatchUpSms;

// Takes the messages that the provider received and that never arrived here, above all opt-outs.
internal sealed record CatchUpSmsCommand : IRequest<bool>;
