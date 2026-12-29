namespace DayByDay.Models.Sms.Dtos.Sms;

// Turns the reminder of one item on or off. Without LeadMinutes it follows the user's settings.
public sealed record SmsReminderRequestDto(bool Enabled, int? LeadMinutes = null);
