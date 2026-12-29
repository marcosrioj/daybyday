using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.ConfigureSmsPhone;

public sealed record ConfigureSmsPhoneCommand(SmsSettingsRequestDto Request) : IRequest<bool>;
