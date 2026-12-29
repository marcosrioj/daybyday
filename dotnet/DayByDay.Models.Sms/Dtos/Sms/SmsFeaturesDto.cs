namespace DayByDay.Models.Sms.Dtos.Sms;

// What is active now. In live mode an admin turns on each one by itself. In simulation all of them work.
public sealed record SmsFeaturesDto(bool Reminders, bool Actions, bool Participants, bool Replies);
