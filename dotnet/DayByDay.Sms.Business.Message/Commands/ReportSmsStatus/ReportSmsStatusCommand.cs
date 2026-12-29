using DayByDay.Sms.Business.Message.Abstractions;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.ReportSmsStatus;

internal sealed record ReportSmsStatusCommand(SmsCallback Callback) : IRequest<bool>;
