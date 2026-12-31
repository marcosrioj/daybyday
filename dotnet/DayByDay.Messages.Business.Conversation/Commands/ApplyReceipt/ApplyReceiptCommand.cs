using DayByDay.Messages.Business.Conversation.Inbound;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.ApplyReceipt;

// Does what one message that arrived asks for. False when it was already done.
internal sealed record ApplyReceiptCommand(Guid ReceiptId, ReplayRun? Replay = null) : IRequest<bool>;
