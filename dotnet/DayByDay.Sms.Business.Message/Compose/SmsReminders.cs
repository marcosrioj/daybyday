using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Common.Persistence.Entities;

namespace DayByDay.Sms.Business.Message.Compose;

// The rows of a phone and a reminder as the reminder rules read them.
internal static class SmsReminders
{
    public static ReminderRules.Settings Settings(PhoneEntry phone, ReminderEntry reminder) =>
        new(
            reminder.LeadMinutes ?? phone.LeadMinutes,
            phone.DayMinute,
            phone.QuietFrom,
            phone.QuietTo,
            LocalTime.Find(phone.Zone) ?? TimeZoneInfo.Utc
        );
}
