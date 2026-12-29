using DayByDay.Sms.Business.Message.Receive;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.AnswerBySms;

// Passes the owner's own words on to the person of one conversation. True when the message was handled, also when nothing
// was sent.
internal sealed record AnswerBySmsCommand(Guid ReceiptId, SmsTarget Target, string Words) : IRequest<bool>;
