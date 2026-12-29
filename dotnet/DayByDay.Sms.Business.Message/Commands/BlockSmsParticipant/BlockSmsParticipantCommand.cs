using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.BlockSmsParticipant;

// Blocked false lets the person write again.
public sealed record BlockSmsParticipantCommand(Guid Id, bool Blocked) : IRequest<bool>;
