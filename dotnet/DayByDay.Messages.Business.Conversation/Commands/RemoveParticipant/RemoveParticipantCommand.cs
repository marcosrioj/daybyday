using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.RemoveParticipant;

public sealed record RemoveParticipantCommand(Guid Id) : IRequest<bool>;
