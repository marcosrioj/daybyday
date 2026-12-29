using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.NoteBySms;

// The owner wrote something from their own phone that answers nothing. True when the message was handled.
internal sealed record NoteBySmsCommand(Guid ReceiptId) : IRequest<bool>;
