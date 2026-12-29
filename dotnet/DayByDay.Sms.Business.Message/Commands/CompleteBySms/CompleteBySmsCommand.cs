using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.CompleteBySms;

// DONE and a code: completes the simple task that the reminder was about.
internal sealed record CompleteBySmsCommand(Guid ReceiptId) : IRequest<bool>;
