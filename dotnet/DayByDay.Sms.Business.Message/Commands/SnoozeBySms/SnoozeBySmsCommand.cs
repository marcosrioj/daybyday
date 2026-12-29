using DayByDay.Sms.Business.Message.Receive;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.SnoozeBySms;

// Moves one reminder by some minutes. True when the message was handled, also when nothing was done.
internal sealed record SnoozeBySmsCommand(Guid ReceiptId, SmsTarget Target, int Minutes) : IRequest<bool>;
