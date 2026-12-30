using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.DispatchSms;

// Decides about one message that waits and sends it when it may go now. False when another worker has it.
internal sealed record DispatchSmsCommand(Guid DispatchId) : IRequest<bool>;
