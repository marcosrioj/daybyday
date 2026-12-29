using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.AnswerBySms;

// REPLY, a code and an answer from the owner.
internal sealed record AnswerBySmsCommand(Guid ReceiptId) : IRequest<bool>;
