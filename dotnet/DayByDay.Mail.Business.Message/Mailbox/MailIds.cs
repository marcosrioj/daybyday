namespace DayByDay.Mail.Business.Message.Mailbox;

// An ID that a caller sends becomes part of a provider address, so it has a plain shape at every provider.
internal static class MailIds
{
    public static bool Valid(string? id) =>
        id is { Length: > 0 and <= 512 }
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '=');
}
