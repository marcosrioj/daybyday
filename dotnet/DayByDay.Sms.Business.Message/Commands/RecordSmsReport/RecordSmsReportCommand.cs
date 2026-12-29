using DayByDay.Sms.Business.Message.Provider;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.RecordSmsReport;

// What the provider says about one attempt: in its answer, in a callback or when it is asked. Source names which.
internal sealed record RecordSmsReportCommand(Guid AttemptId, SmsReport Report, string Source)
    : IRequest<bool>;
