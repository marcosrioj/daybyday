namespace DayByDay.Models.Messages.Dtos.Sms;

// What is active now. In live mode an admin turns on each one by itself. In simulation all of them work. Responsibility
// lets the user text people who did not agree.
public sealed record SmsFeaturesDto(
    bool Reminders,
    bool Actions,
    bool Participants,
    bool Replies,
    bool Responsibility
);
