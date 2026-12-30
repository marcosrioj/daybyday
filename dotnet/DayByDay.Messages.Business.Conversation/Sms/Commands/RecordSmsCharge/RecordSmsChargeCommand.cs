using DayByDay.Models.Messages.Dtos.Admin;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.RecordSmsCharge;

public sealed record RecordSmsChargeCommand(SmsChargeRequestDto Request) : IRequest<bool>;
