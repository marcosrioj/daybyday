using DayByDay.Models.Sms.Dtos.Admin;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.RecordSmsCharge;

public sealed record RecordSmsChargeCommand(SmsChargeRequestDto Request) : IRequest<bool>;
