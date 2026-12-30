using DayByDay.Messages.Business.Conversation.Sms.Abstractions;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ReportSmsStatus;

internal sealed record ReportSmsStatusCommand(SmsCallback Callback) : IRequest<bool>;
