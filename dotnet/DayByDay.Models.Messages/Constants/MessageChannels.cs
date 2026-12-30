namespace DayByDay.Models.Messages.Constants;

// How a message travels. A channel can have several providers, and a user can have an account at more than one of them.
public static class MessageChannels
{
    public const string Sms = "sms";
    public const string Email = "email";

    public static readonly string[] All = [Sms, Email];
}
