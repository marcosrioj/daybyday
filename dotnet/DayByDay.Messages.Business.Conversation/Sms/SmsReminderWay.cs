using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Reminders;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Planning.Business.TaskItem.BusinessRules;

namespace DayByDay.Messages.Business.Conversation.Sms;

// The verified phone of the user and their number.
internal sealed record SmsReminderWay(PhoneEntry Phone, SmsStore.Route Route, DateTimeOffset? AgreedUtc)
    : ReminderWay(For(Phone), AgreedUtc, null)
{
    public static ReminderRules.Settings For(PhoneEntry phone) =>
        new(
            phone.LeadMinutes,
            phone.DayMinute,
            phone.QuietFrom,
            phone.QuietTo,
            LocalTime.Find(phone.Zone) ?? TimeZoneInfo.Utc
        );
}
