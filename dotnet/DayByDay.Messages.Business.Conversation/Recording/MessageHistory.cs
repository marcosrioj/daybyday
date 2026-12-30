using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Models.Messages.Constants;

namespace DayByDay.Messages.Business.Conversation.Recording;

// Puts what happened by text message in the activity of the user, linked to the task or event it was about. The log keeps
// who, what and the outcome. It never holds a text or more than the last digits of a phone.
internal sealed class MessageHistory(IChangeLog log)
{
    // The way in which a text message or an email does something for the user. The activity has used both words for long.
    public const string Source = "sms";
    public const string Email = "mail";

    public static string SourceOf(string channel) => channel == MessageChannels.Sms ? Source : Email;

    // What belongs to no record of the planner. One conversation, message, draft or label is named after it.
    public const string Target = "messages";

    // Item is null for a message of a free conversation.
    public Task Record(string action, PlannerItem? item, string field, string? before, string? after) =>
        log.Record(action, item?.Target ?? Target, new FieldChange(field, before, after));

    public Task Record(string action, string field, string? before, string? after) =>
        log.Record(action, Target, new FieldChange(field, before, after));

    public Task Record(string action, string target, params FieldChange[] changes) =>
        log.Record(action, target, changes);
}
