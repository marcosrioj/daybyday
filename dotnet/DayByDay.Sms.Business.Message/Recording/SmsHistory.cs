using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Sms.Business.Message.Items;

namespace DayByDay.Sms.Business.Message.Recording;

// Puts what happened by text message in the activity of the user, linked to the task or event it was about. The log keeps
// who, what and the outcome. It never holds a text or more than the last digits of a phone.
internal sealed class SmsHistory(IChangeLog log)
{
    // The channel of work that a text message or the worker does for the user.
    public const string Source = "sms";

    // Changes of the user's phone and participants belong to no record of the planner.
    public const string Settings = "sms";

    // Item is null for a message of a free conversation.
    public Task Record(string action, SmsItem? item, string field, string? before, string? after) =>
        log.Record(action, item?.Target ?? Settings, new FieldChange(field, before, after));

    public Task Record(string action, string field, string? before, string? after) =>
        log.Record(action, Settings, new FieldChange(field, before, after));

    public Task Record(string action, string target, params FieldChange[] changes) =>
        log.Record(action, target, changes);
}
