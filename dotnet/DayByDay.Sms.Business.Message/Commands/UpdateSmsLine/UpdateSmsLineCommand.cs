using DayByDay.Models.Sms.Dtos.Admin;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.UpdateSmsLine;

public sealed record UpdateSmsLineCommand(Guid Id, SmsLineUpdateRequestDto Request) : IRequest<bool>;
