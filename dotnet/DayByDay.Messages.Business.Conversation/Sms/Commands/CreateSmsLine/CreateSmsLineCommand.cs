using DayByDay.Models.Messages.Dtos.Admin;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.CreateSmsLine;

public sealed record CreateSmsLineCommand(SmsLineRequestDto Request) : IRequest<Guid>;
