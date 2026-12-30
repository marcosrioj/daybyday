namespace DayByDay.Models.Messages.Constants;

// Shared by validation, the REST routes and the web app.
public static class SmsLimits
{
    // The text that a person writes in one message. The rendered message adds the sender and, in the first one, how to stop.
    public const int MaxText = 480;

    // A longer message costs more and is delivered less reliably, so a rendered message holds at most this many segments.
    public const int MaxSegments = 6;

    // A phone number as somebody writes it, with spaces and signs.
    public const int MaxNumber = 32;

    public const int MaxSender = 40;
    public const int MaxEvidence = 500;
    public const int MaxLabel = 60;
    public const int MaxReference = 120;

    // What one user may keep. The list of participants fills itself with every number that the user texts.
    public const int MaxParticipants = 1_000;
    public const int MaxDrafts = 50;

    // How many messages a person who never agreed can get before they answer.
    public const int MaxUnanswered = 2;

    // The form that a provider posts for one message or one status.
    public const int MaxCallbackBytes = 32 * 1024;
}
