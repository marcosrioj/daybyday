namespace DayByDay.Mail.Business.Message;

// Google Cloud Pub/Sub delivers Gmail notifications here, through the private connector only.
public static class MailPush
{
    public const string Path = "/api/mail/push";
}
