using DayByDay.Models.Messages.Dtos.Admin;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.UpdateSmsLine;

public sealed record UpdateSmsLineCommand(Guid Id, SmsLineUpdateRequestDto Request) : IRequest<bool>;
