using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.EndSmsAssignment;

public sealed record EndSmsAssignmentCommand(Guid LineId) : IRequest<bool>;
