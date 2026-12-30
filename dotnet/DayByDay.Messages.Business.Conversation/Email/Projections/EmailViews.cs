using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email.Projections;

// Opens saved emails for a page and an assistant. What somebody wrote now and what they quoted stay apart, because most of a
// long conversation is in it several times.
internal sealed class EmailViews(IEnumerable<IEmailProvider> providers)
{
    // In a list of messages. One message by itself shows as much as the mailbox would.
    private const int MaxQuoted = 4_000;

    // Text is what the writer said.
    public sealed record View(string Text, MessageEmailDto Email, MessageOriginDto? Origin);

    public async Task<Dictionary<Guid, View>> Of(
        MessagesDbContext db,
        UserKey key,
        IReadOnlyList<MessageEntry> rows,
        bool whole,
        CancellationToken ct
    )
    {
        var messages = rows.Where(row => row.Channel == MessageChannels.Email).ToDictionary(row => row.Id);
        if (messages.Count == 0)
        {
            return [];
        }
        var ids = messages.Keys.ToArray();
        var emails = await db.Emails.AsNoTracking().Where(row => ids.Contains(row.Id)).ToArrayAsync(ct);
        var files = (
            await db
                .Attachments.AsNoTracking()
                .Where(row => ids.Contains(row.MessageId))
                .OrderBy(row => row.Position)
                .ToArrayAsync(ct)
        ).ToLookup(row => row.MessageId);
        var mailboxes = await MessageAccounts.Mailboxes(
            db,
            [.. emails.Select(row => row.MailboxId).Distinct()],
            ct
        );
        return emails.ToDictionary(
            row => row.Id,
            row => Of(key, messages[row.Id], row, [.. files[row.Id]], mailboxes[row.MailboxId], whole)
        );
    }

    private View Of(
        UserKey key,
        MessageEntry message,
        EmailEntry row,
        AttachmentEntry[] files,
        MailboxEntry mailbox,
        bool whole
    )
    {
        var headers = key.Open(row);
        var parts = WrittenRules.Split(key.OpenBody(message.Id, message.Body));
        var text = TextRules.Cut(
            parts.New,
            whole ? EmailLimits.MaxMessageText : EmailLimits.MaxThreadMessageText
        );
        var quoted = TextRules.Cut(parts.Earlier, whole ? EmailLimits.MaxMessageText : MaxQuoted);
        return new(
            text,
            new(
                headers.Subject,
                headers.Sender,
                headers.ReplyTo,
                headers.To,
                headers.Cc,
                headers.Bcc,
                row.Nature,
                row.Verified,
                row.Kept,
                row.Shortened || text.Length < parts.New.Length || quoted.Length < parts.Earlier.Length,
                row.Seen,
                row.Starred,
                row.Inbox,
                row.Spam,
                row.Trashed,
                row.MissingUtc != null,
                quoted,
                [
                    .. files.Select(file => new MessageFileDto(
                        file.Id,
                        key.OpenFile(file.Id, file.Name),
                        file.ContentType,
                        file.SizeBytes
                    )),
                ],
                row.ExternalId,
                row.ThreadId,
                row.DraftId,
                row is { ThreadId: { } thread, MissingUtc: null } ? Link(mailbox, thread) : null
            ),
            Origin(mailbox, headers.Id, row.ExternalId)
        );
    }

    // Opens a conversation, or a message by its own ID, in the web page of the mail service.
    public string? Link(MailboxEntry mailbox, string thread) =>
        Provider(mailbox)?.WebLink(mailbox.Address, thread);

    // The Message-ID is the same for every copy of an email. One without it goes by its ID in the mailbox.
    private MessageOriginDto? Origin(MailboxEntry mailbox, string id, string? remote) =>
        Provider(mailbox) is { } provider && (id.Length > 0 || remote != null)
            ? new(provider.Source, id.Length > 0 ? id : remote!)
            : null;

    private IEmailProvider? Provider(MailboxEntry mailbox) =>
        providers.SingleOrDefault(provider => provider.Id == mailbox.Provider);
}
