using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email.Compose;

// Turns what somebody wants to send into the exact email, for a preview, a draft and a send, so that all of them see the same.
// Everything is read and checked here, so a missing file or a wrong address sends nothing.
internal sealed class EmailLetters(MessageStore store, EmailFiles files)
{
    // Which email is meant: one that is saved here, or one that only the mailbox has.
    public sealed record Origin(Guid? Id, string? RemoteId = null);

    // The email as the mailbox has it now, else as it is saved here.
    public async Task<EmailParent> Parent(EmailSession session, Origin origin, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var row =
            origin.Id is { } id
                ? await db.Emails.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
                    ?? throw new ApiErrorException("message_missing", 404)
            : MailboxRules.RemoteId(origin.RemoteId) is { } remote
                ? await db
                    .Emails.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.MailboxId == session.Id && row.ExternalId == remote, ct)
            : null;
        if (row != null && row.MailboxId != session.Id)
        {
            throw new ApiErrorException("message_account_mismatch", 409);
        }
        var name = row?.ExternalId ?? origin.RemoteId;
        if (name != null && session.Provider is IEmailReader reader)
        {
            try
            {
                var item = await reader.Get(session.Token, name, ct);
                return new(row?.Id, item.Id, item.ThreadId, EmailReading.Read(reader, item), item);
            }
            catch (ApiErrorException error) when (error.Message == "email_missing" && row is { Kept: true })
            {
                // Somebody deleted it there. The copy here still says enough for an answer.
            }
        }
        if (row is not { Kept: true })
        {
            throw new ApiErrorException("email_missing", 404);
        }
        var message = await db.Messages.AsNoTracking().SingleAsync(item => item.Id == row.Id, ct);
        var key = await store.Key(ct);
        return new(row.Id, row.ExternalId, row.ThreadId, EmailReading.Read(key, message, row), null);
    }

    public async Task<EmailLetter> New(
        EmailSession session,
        EmailSendRequestDto request,
        CancellationToken ct
    )
    {
        var message = EmailRules.Validate(request);
        return new(
            MessageEntry.Text,
            Headers(session, message.To, message.Cc, message.Bcc, message.Subject, ""),
            message.Body,
            message.Body,
            await files.Read(session, message.Attachments, files.Current, ct),
            null,
            null
        );
    }

    public async Task<EmailLetter> Reply(
        EmailSession session,
        EmailParent parent,
        MessageReplyRequestDto request,
        CancellationToken ct
    )
    {
        var options = request.Email ?? new();
        var body = EmailRules.Body(request.Text);
        var addedCc = EmailRules.Addresses("cc", options.Cc);
        var addedBcc = EmailRules.Addresses("bcc", options.Bcc);
        var attachments = EmailRules.Attachments(options.Attachments);
        var (to, first) = EmailCompose.Recipients(parent.Content, session.Email, options.ReplyAll);
        var cc = first
            .Concat(addedCc)
            .Except(to, StringComparer.OrdinalIgnoreCase)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var bcc = addedBcc.Except(to.Concat(cc), StringComparer.OrdinalIgnoreCase).ToArray();
        if (to.Length == 0)
        {
            throw EmailRules.Invalid("messageId", "The message has no address to reply to.");
        }
        EmailRules.Recipients(to, cc, bcc);
        return new(
            MessageEntry.Reply,
            Headers(
                session,
                to,
                cc,
                bcc,
                EmailCompose.ReplySubject(parent.Content),
                EmailCompose.Answers(parent.Content)
            ),
            body,
            options.Quote ? EmailCompose.Quote(body, parent.Content) : body,
            await files.Read(session, attachments, files.Current, ct),
            parent,
            parent.ThreadId
        );
    }

    public async Task<EmailLetter> Forward(
        EmailSession session,
        EmailParent parent,
        MessageForwardRequestDto request,
        CancellationToken ct
    )
    {
        var (to, cc, bcc, body, uploads) = MailboxRules.Validate(request);
        var limits = files.Current;
        var added = await files.Read(session, uploads, limits, ct);
        EmailRules.Attachment[] copied = [];
        if (request.IncludeAttachments)
        {
            copied =
                parent.Item == null
                    ? throw EmailRules.Invalid(
                        "includeAttachments",
                        "The mailbox no longer has the message with its files. Forward it without them."
                    )
                    : await EmailCompose.Files(
                        session.Use<IEmailReader>(),
                        session.Token,
                        parent.Item,
                        limits,
                        limits.Bytes - added.Sum(file => (long)file.Data.Length),
                        ct
                    );
        }
        EmailRules.Attachment[] attached = [.. copied, .. added];
        if (attached.Length > limits.Files)
        {
            throw limits.Exceeded();
        }
        return new(
            MessageEntry.Forward,
            Headers(session, to, cc, bcc, EmailCompose.ForwardSubject(parent.Content), ""),
            body,
            EmailCompose.Forwarded(body, parent.Content),
            attached,
            parent,
            null
        );
    }

    // A draft may still miss its recipients. One that answers a message takes the subject and the recipients from it.
    public async Task<EmailLetter> Draft(
        EmailSession session,
        EmailParent? parent,
        EmailDraftRequestDto request,
        CancellationToken ct
    )
    {
        var (draft, subject) = MailboxRules.Validate(request);
        var (to, cc) = (draft.To, draft.Cc);
        if (parent != null && to.Length == 0)
        {
            var found = EmailCompose.Recipients(parent.Content, session.Email, request.ReplyAll);
            to = [.. found.To.Except(cc.Concat(draft.Bcc), StringComparer.OrdinalIgnoreCase)];
            cc = [.. cc, .. found.Cc.Except(cc.Concat(draft.Bcc), StringComparer.OrdinalIgnoreCase)];
        }
        EmailRules.Recipients(to, cc, draft.Bcc);
        return new(
            parent == null ? MessageEntry.Text : MessageEntry.Reply,
            Headers(
                session,
                to,
                cc,
                draft.Bcc,
                parent == null ? subject! : EmailCompose.ReplySubject(parent.Content),
                parent == null ? "" : EmailCompose.Answers(parent.Content)
            ),
            draft.Body,
            draft.Body,
            await files.Read(session, draft.Attachments, files.Current, ct),
            parent,
            parent?.ThreadId
        );
    }

    // The next version of a draft. It keeps the files that the caller does not mention.
    public async Task<EmailLetter> Change(
        EmailSession session,
        EmailLetter draft,
        EmailDraftUpdateRequestDto request,
        CancellationToken ct
    )
    {
        var (changed, subject) = MailboxRules.Validate(request);
        return draft with
        {
            Headers = draft.Headers with
            {
                To = changed.To,
                Cc = changed.Cc,
                Bcc = changed.Bcc,
                Subject = subject ?? draft.Headers.Subject,
            },
            Own = changed.Body,
            Text = changed.Body,
            Files =
                request.Attachments == null
                    ? draft.Files
                    : await files.Read(session, changed.Attachments, files.Current, ct),
        };
    }

    // The user's own words to one person, as an answer to the last email that this person wrote.
    public static EmailLetter Answer(
        string self,
        string address,
        EmailParent? parent,
        string subject,
        string words
    ) =>
        new(
            MessageEntry.Reply,
            new(
                "",
                parent == null ? "" : EmailCompose.Answers(parent.Content),
                parent == null ? subject : EmailCompose.ReplySubject(parent.Content),
                self,
                [],
                [address],
                [],
                []
            ),
            words,
            words,
            [],
            parent,
            parent?.ThreadId
        );

    private static EmailHeaders Headers(
        EmailSession session,
        string[] to,
        string[] cc,
        string[] bcc,
        string subject,
        string references
    ) => new("", references, subject, session.Email, [], to, cc, bcc);
}
