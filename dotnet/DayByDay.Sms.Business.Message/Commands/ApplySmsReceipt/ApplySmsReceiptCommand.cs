using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.ApplySmsReceipt;

// Does what one message that arrived asks for. False when it was already done.
internal sealed record ApplySmsReceiptCommand(Guid ReceiptId) : IRequest<bool>;
