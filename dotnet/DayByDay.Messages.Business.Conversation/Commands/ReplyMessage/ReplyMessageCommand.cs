using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.ReplyMessage;

// Answers one message, or the newest one of a conversation.
internal sealed record ReplyMessageCommand(MessageRefDto Message, MessageReplyRequestDto Request)
    : IRequest<MessageSendResultDto>;
