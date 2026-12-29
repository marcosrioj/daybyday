using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.ConfirmBySms;

// CONFIRM and a code: a participant says that they come.
internal sealed record ConfirmBySmsCommand(Guid ReceiptId) : IRequest<bool>;
