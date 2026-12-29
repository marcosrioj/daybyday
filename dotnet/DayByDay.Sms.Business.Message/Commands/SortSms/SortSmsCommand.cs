using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.SortSms;

// OpenAI looks for a task or an event in the message that was kept for this receipt. True when it did something in the
// planner or suggested it.
internal sealed record SortSmsCommand(Guid ReceiptId) : IRequest<bool>;
