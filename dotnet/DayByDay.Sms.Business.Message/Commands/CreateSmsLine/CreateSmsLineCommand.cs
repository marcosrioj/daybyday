using DayByDay.Models.Sms.Dtos.Admin;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.CreateSmsLine;

public sealed record CreateSmsLineCommand(SmsLineRequestDto Request) : IRequest<Guid>;
