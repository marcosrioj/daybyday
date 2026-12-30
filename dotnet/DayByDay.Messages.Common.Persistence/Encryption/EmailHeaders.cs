namespace DayByDay.Messages.Common.Persistence.Encryption;

// What the headers of an email say, readable. An address is written as in the email, with the name when there is one.
// References are the IDs that the email answers, oldest first, separated by spaces.
public sealed record EmailHeaders(
    string Id,
    string References,
    string Subject,
    string Sender,
    string[] ReplyTo,
    string[] To,
    string[] Cc,
    string[] Bcc
)
{
    public static readonly EmailHeaders None = new("", "", "", "", [], [], [], []);
}
