using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.SortMessage;

// OpenAI looks for a task or an event in the message that was kept for this receipt. True when it did something in the
// planner, offered it or suggested it.
internal sealed record SortMessageCommand(
    Guid ReceiptId,
    ReplayRun? Replay = null,
    OpenAiModelDto? ReplyModel = null
) : IRequest<bool>;
