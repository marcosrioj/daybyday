namespace DayByDay.Messages.Business.Conversation.Email;

// Google Cloud Pub/Sub delivers Gmail notifications here, through the private connector only.
public static class EmailPush
{
    public const string Path = "/api/mail/push";
}
