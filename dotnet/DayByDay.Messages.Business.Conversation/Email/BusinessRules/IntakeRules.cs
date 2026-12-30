using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Common.Persistence.Encryption;

namespace DayByDay.Messages.Business.Conversation.Email.BusinessRules;

// Which messages of a mailbox belong to its conversations, by where the mailbox has them. The others are not saved here.
internal static class IntakeRules
{
    // The parts of an inbox in which a mailbox puts what no person wrote to the user alone.
    private static readonly string[] Categories =
    [
        "CATEGORY_PROMOTIONS",
        "CATEGORY_SOCIAL",
        "CATEGORY_FORUMS",
    ];

    // Why it is no message that arrived or was sent, or null.
    public static string? Left(EmailContent content) =>
        content.Has(EmailRows.Draft) ? EmailReasons.Draft
        : content.Has(EmailRows.Spam) ? EmailReasons.Spam
        : content.Has(EmailRows.Trash) ? EmailReasons.Trash
        : null;

    public static bool InCategory(EmailContent content) => Categories.Any(content.Has);

    // Whether the user of this address wrote to nobody but themselves.
    public static bool IsToSelf(EmailHeaders headers, string address)
    {
        string[] recipients = [.. headers.To, .. headers.Cc, .. headers.Bcc];
        return recipients.Length > 0
            && recipients.All(recipient => recipient.Equals(address, StringComparison.OrdinalIgnoreCase));
    }
}
