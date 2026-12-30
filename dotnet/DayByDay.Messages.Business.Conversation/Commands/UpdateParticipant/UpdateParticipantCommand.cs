using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.UpdateParticipant;

public sealed record UpdateParticipantCommand(Guid Id, MessageParticipantUpdateRequestDto Request)
    : IRequest<bool>;
