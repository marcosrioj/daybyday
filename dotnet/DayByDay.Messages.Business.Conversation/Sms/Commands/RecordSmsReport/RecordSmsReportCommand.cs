using DayByDay.Messages.Business.Conversation.Sms.Provider;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.RecordSmsReport;

// What the provider says about one attempt: in its answer, in a callback or when it is asked. Source names which.
internal sealed record RecordSmsReportCommand(Guid AttemptId, SmsReport Report, string Source)
    : IRequest<bool>;
