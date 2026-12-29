using DayByDay.Sms.Business.Message.Receive;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.WriteBySms;

// Another person wrote in one conversation. Confirms says that they come to its appointment. True when the message was
// handled.
internal sealed record WriteBySmsCommand(Guid ReceiptId, SmsTarget Target, bool Confirms) : IRequest<bool>;
