using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.EndSmsAssignment;

public sealed record EndSmsAssignmentCommand(Guid LineId) : IRequest<bool>;
