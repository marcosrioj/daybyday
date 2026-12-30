using DayByDay.Models.Messages.Dtos.Admin;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.AssignSmsLine;

public sealed record AssignSmsLineCommand(Guid LineId, SmsAssignmentRequestDto Request) : IRequest<bool>;
