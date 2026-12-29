using DayByDay.Models.Sms.Dtos.Admin;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.AssignSmsLine;

public sealed record AssignSmsLineCommand(Guid LineId, SmsAssignmentRequestDto Request) : IRequest<bool>;
