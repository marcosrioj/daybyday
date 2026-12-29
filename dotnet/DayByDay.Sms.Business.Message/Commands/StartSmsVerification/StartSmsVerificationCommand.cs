using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.StartSmsVerification;

public sealed record StartSmsVerificationCommand(SmsVerificationRequestDto Request) : IRequest<Guid>;
