namespace DayByDay.Models.Messages.Constants;

// What holds for the messages of every channel. EmailLimits and SmsLimits have what only one of them knows.
public static class MessageLimits
{
    // The name that a user gives to a person.
    public const int MaxName = 60;

    // The words of a search.
    public const int MaxSearch = 100;

    // Reminders of one user.
    public const int MaxReminders = 500;

    // How many tasks and events a conversation can have besides the one with which it began.
    public const int MaxLinks = 20;

    // Pages of conversations and of messages that wait for a review.
    public const int MaxPage = 50;

    // Each replay can ask the model twice per message.
    public const int MaxReplay = 20;
    public const int DefaultReplay = 10;

    // The messages of one conversation that a read returns, newest last.
    public const int MaxMessages = 100;

    // How long before the start a reminder may come, in minutes. Two weeks.
    public const int MaxLead = 20_160;

    // SNOOZE accepts these minutes, and means the usual ones when it names none.
    public const int MinSnooze = 5;
    public const int UsualSnooze = 30;
    public const int MaxSnooze = 1_440;
}
