using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.SnoozeBySms;

// SNOOZE, a code and a number of minutes: sends the same reminder again later.
internal sealed record SnoozeBySmsCommand(Guid ReceiptId) : IRequest<bool>;
