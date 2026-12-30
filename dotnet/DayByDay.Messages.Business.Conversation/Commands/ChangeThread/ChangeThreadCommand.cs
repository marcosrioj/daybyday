using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.ChangeThread;

public sealed record ChangeThreadCommand(Guid Id, MessageThreadChangeRequestDto Request) : IRequest<bool>;
