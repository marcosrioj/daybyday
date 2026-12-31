using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.ReprocessMessages;

public sealed record ReprocessMessagesCommand(MessageReplayRequestDto Request)
    : IRequest<MessageReplayReport>;
