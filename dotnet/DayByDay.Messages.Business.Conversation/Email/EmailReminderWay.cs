using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Reminders;
using DayByDay.Messages.Common.Persistence.Entities;

namespace DayByDay.Messages.Business.Conversation.Email;

// A mailbox of the user, which writes to itself.
internal sealed record EmailReminderWay(MailboxEntry Mailbox, TimeZoneInfo Zone)
    : ReminderWay(For(Zone), null, Mailbox.Id)
{
    // A date without a time stands for nine in the morning. A mailbox makes no noise at night, so it has no quiet hours.
    private const int Lead = 60;
    private const int Morning = 9 * 60;

    public static ReminderRules.Settings For(TimeZoneInfo zone) => new(Lead, Morning, 0, 0, zone);
}
