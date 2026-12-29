using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.AskBySms;

// ASK, a code and a question from a participant.
internal sealed record AskBySmsCommand(Guid ReceiptId) : IRequest<bool>;
