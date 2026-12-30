using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Email.Compose;

// Names exactly one email: the account, the recipients, the words, the files, what it answers and the version of its draft.
// Each preview gives another name, so the same words can be sent again on purpose, and one approval sends once.
internal sealed class EmailApprovals(ILookupDigest digest)
{
    private const int Length = 32;
    private const int Nonce = 8;

    public string New(EmailLetter letter, Guid account, string draft) =>
        Of(letter, account, draft, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(Nonce / 2)));

    // Draft names a saved draft with its version, or is empty.
    public void Check(string approval, EmailLetter letter, Guid account, string draft)
    {
        if (
            approval.Length != Length
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(approval),
                Encoding.UTF8.GetBytes(Of(letter, account, draft, approval[..Nonce]))
            )
        )
        {
            throw new ApiErrorException("message_approval_changed", 409);
        }
    }

    private string Of(EmailLetter letter, Guid account, string draft, string nonce)
    {
        var headers = letter.Headers;
        var text = new StringBuilder();
        string[] parts =
        [
            nonce,
            account.ToString("N"),
            draft,
            string.Join('\n', headers.To),
            string.Join('\n', headers.Cc),
            string.Join('\n', headers.Bcc),
            headers.Subject,
            letter.Text,
            // Whatever changes a saved draft gives it another version, which so stands for its files and for what it answers.
            // The mailbox may hold these, and then they look different from the ones that were uploaded.
            .. draft.Length > 0 ? [] : Unsaved(letter),
        ];
        foreach (var part in parts)
        {
            // The length keeps two different emails from giving the same text.
            text.Append(CultureInfo.InvariantCulture, $"{part.Length}:").Append(part);
        }
        return nonce
            + digest.Of(text.ToString(), "messages.email.approval")[..(Length - Nonce)].ToLowerInvariant();
    }

    private static IEnumerable<string> Unsaved(EmailLetter letter) =>
        letter
            .Files.Select(file =>
                $"{file.FileName}\n{file.ContentType}\n{Convert.ToHexString(SHA256.HashData(file.Data))}"
            )
            .Prepend(letter.Parent?.RemoteId ?? letter.Parent?.Id?.ToString("N") ?? "")
            .Prepend(letter.Kind);
}
