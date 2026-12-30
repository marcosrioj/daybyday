using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.SendMessage;

// Sends a new message that has no draft.
internal sealed record SendMessageCommand(MessageComposeRequestDto Request) : IRequest<MessageSendResultDto>;
