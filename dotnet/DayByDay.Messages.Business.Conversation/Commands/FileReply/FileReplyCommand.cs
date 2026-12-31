using DayByDay.Messages.Business.Conversation.Inbound;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.FileReply;

// Another person wrote, in the conversation that they answer or, without a target, on their own account. Confirms says that
// they come to its appointment, Missed why OpenAI did not read it, and Asked that it did. Without a confirmation the message can
// still belong in the planner, which is looked at next. True when the message was handled.
internal sealed record FileReplyCommand(
    Arrival Arrival,
    ReplyTarget? Target,
    bool Confirms,
    string? Missed = null,
    bool Asked = false
) : IRequest<bool>;
