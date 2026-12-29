namespace DayByDay.Models.Sms.Constants;

// Shared by validation, the REST routes and the web app.
public static class SmsLimits
{
    // The text that a person writes in one message. The rendered message adds the sender and, in the first one, how to stop.
    public const int MaxText = 480;

    // A longer message costs more and is delivered less reliably, so a rendered message holds at most this many segments.
    public const int MaxSegments = 6;

    public const int MaxName = 60;

    // A phone number as somebody writes it, with spaces and signs.
    public const int MaxNumber = 32;

    public const int MaxSender = 40;
    public const int MaxEvidence = 500;
    public const int MaxLabel = 60;
    public const int MaxReference = 120;
    public const int MaxSearch = 100;

    // What one user may keep. The list of participants fills itself with every number that the user texts.
    public const int MaxParticipants = 1_000;
    public const int MaxReminders = 500;
    public const int MaxDrafts = 50;

    // How many tasks and events a conversation can have besides the one with which it began.
    public const int MaxLinks = 20;

    // How many messages a person who never agreed can get before they answer.
    public const int MaxUnanswered = 2;

    // Pages of conversations and of messages that wait for a review.
    public const int MaxPage = 50;

    // The messages of one conversation that a read returns, newest last.
    public const int MaxMessages = 100;

    // How long before the start a reminder may come, in minutes. Two weeks.
    public const int MaxLead = 20_160;

    // SNOOZE accepts these minutes, and means the usual ones when it names none.
    public const int MinSnooze = 5;
    public const int UsualSnooze = 30;
    public const int MaxSnooze = 1_440;

    // The form that a provider posts for one message or one status.
    public const int MaxCallbackBytes = 32 * 1024;
}
