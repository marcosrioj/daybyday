using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.BlockParticipant;

// Blocked false lets the person write again.
public sealed record BlockParticipantCommand(Guid Id, bool Blocked) : IRequest<bool>;
