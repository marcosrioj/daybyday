using DayByDay.Models.Messages.Dtos.Sms;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ConfigureSmsPhone;

public sealed record ConfigureSmsPhoneCommand(SmsSettingsRequestDto Request) : IRequest<bool>;
