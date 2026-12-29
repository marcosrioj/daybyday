using DayByDay.Sms.Business.Message.Receive;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.CompleteBySms;

// Completes the task of one reminder. True when the message was handled, also when nothing was done.
internal sealed record CompleteBySmsCommand(Guid ReceiptId, SmsTarget Target) : IRequest<bool>;
