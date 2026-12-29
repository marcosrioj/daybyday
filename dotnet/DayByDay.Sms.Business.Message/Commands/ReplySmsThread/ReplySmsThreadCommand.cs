using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.ReplySmsThread;

public sealed record ReplySmsThreadCommand(Guid Id, SmsReplyRequestDto Request) : IRequest<SmsSendResultDto>;
