using DayByDay.Common.Infrastructure.Telemetry;

namespace DayByDay.Messages.Business.Conversation.Sms.Recording;

// Puts what an admin changed in their own activity, as the other administrative changes are. The number is masked.
internal sealed class SmsAudit(IChangeLog log)
{
    public Task Record(string action, Guid line, params FieldChange[] changes) =>
        log.Record(action, $"sms_line={line:D}", changes);

    public Task Record(string action, params FieldChange[] changes) => log.Record(action, "sms", changes);
}
