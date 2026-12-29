using DayByDay.Sms.Business.Message.Abstractions;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.ReceiveSms;

internal sealed record ReceiveSmsCommand(SmsCallback Callback) : IRequest<bool>;
