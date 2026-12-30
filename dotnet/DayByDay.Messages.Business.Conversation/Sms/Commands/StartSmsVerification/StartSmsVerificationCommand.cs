using DayByDay.Models.Messages.Dtos.Sms;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.StartSmsVerification;

public sealed record StartSmsVerificationCommand(SmsVerificationRequestDto Request) : IRequest<Guid>;
