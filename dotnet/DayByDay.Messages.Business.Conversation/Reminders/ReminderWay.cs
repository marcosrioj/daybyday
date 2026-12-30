using DayByDay.Messages.Business.Conversation.BusinessRules;

namespace DayByDay.Messages.Business.Conversation.Reminders;

// How reminders reach the user on one channel now. Usual is what they chose for all of them. Since is when they last agreed to
// reminders there, or null when the wish for one reminder says so by itself. MailboxId is set for email.
internal abstract record ReminderWay(ReminderRules.Settings Usual, DateTimeOffset? SinceUtc, Guid? MailboxId);
