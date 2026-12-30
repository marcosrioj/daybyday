using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ControlSms;

// STOP, START and HELP, in English and in French, and a clear request in other words.
internal sealed record ControlSmsCommand(Guid ReceiptId) : IRequest<bool>;
