namespace DayByDay.Messages.Business.Conversation.Email.Mailbox;

// An ID that a caller sends becomes part of a provider address, so it has a plain shape at every provider.
internal static class EmailIds
{
    public static bool Valid(string? id) =>
        id is { Length: > 0 and <= 512 }
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '=');
}
