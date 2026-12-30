using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ReceiveSms;

internal sealed record ReceiveSmsCommand(SmsCallback Callback) : IRequest<bool>;
