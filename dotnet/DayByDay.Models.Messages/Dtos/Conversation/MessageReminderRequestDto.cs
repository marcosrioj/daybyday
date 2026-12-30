namespace DayByDay.Models.Messages.Dtos.Conversation;

// Turns the reminder of one item on or off, by text message or by email to the user's own mailbox. AccountId names the mailbox
// when there are several. Without LeadMinutes it follows the settings of the channel.
public sealed record MessageReminderRequestDto(
    bool Enabled,
    int? LeadMinutes = null,
    string Channel = "sms",
    Guid? AccountId = null
);
